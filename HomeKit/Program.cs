using System.Text.Json;
using System.Text.Json.Nodes;
using OrbitMesh.Package;

namespace OrbitMesh.HomeKit;

/// <summary>
/// Brings HomeKit accessories (an ecobee thermostat and its remote sensors, plugs, lights, sensors...) into OrbitMesh
/// through a <c>hap-gateway</c>. The gateway is the HomeKit controller: it holds the pairings and talks the protocol on
/// the LAN. This package keeps nothing - no pairing, no key - it only calls the gateway's HTTP API with an API key, so
/// the Edge running it needs nothing but a route to the gateway, and losing it loses no state.
///
/// At start (and every 60 s) it reads the accessory list, then follows the gateway's event stream: every accessory becomes
/// one telemetry item (<see cref="ThermostatInformations"/>, <see cref="PlugInformations"/> or
/// <see cref="SensorInformations"/>), named <c>HomeKit-&lt;pairing&gt;-&lt;aid&gt;</c>. Commands are written back through the same API.
/// </summary>
public sealed class HomeKitPackage : IPackage
{
    // The Server forgets telemetry across its own restarts, and a quiet sensor can stay silent for hours: the last known
    // state of every accessory is pushed again on this period, with a lifetime a few periods long, so that when the package
    // or the gateway goes away the items expire instead of showing stale values for ever.
    private static readonly TimeSpan ResyncInterval = TimeSpan.FromSeconds(60);
    private const int TelemetryItemLifetimeSeconds = 300;
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private readonly Dictionary<string, HkAccessory> _accessories = new();

    private CancellationTokenSource? _cts;
    private GatewayClient? _client;

    public static void Main(string[] args) => PackageHost.Start<HomeKitPackage>(args);

    public void OnStart()
    {
        PackageHost.WriteInfo("Package starting - IsRunning: {0} - IsConnected: {1}", PackageHost.IsRunning, PackageHost.IsConnected);
        PackageHost.TryGetSettingValue<string>("GatewayUrl", out var url, string.Empty);
        PackageHost.TryGetSettingValue<string>("ApiKey", out var apiKey, string.Empty);
        if (!TryParseGatewayUrl(url, out var baseUri))
        {
            PackageHost.WriteError("Setting GatewayUrl is '{0}': it must be the address of the hap-gateway, like http://192.168.1.20:8480", url ?? string.Empty);
            return;
        }
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            PackageHost.WriteError("Setting ApiKey is empty: create an API key in the hap-gateway's Access tab (scopes accessories:read and accessories:write)");
            return;
        }

        _client = new GatewayClient(baseUri, apiKey.Trim());
        _cts = new CancellationTokenSource();
        _ = RunAsync(_client, _cts.Token);
    }

    public void OnPreShutdown() => _cts?.Cancel();

    public void OnShutdown()
    {
        _client?.Dispose();
        _cts?.Dispose();
    }

    internal static bool TryParseGatewayUrl(string? url, out Uri baseUri)
    {
        baseUri = null!;
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https") || parsed.Host.Length == 0)
        {
            return false;
        }
        baseUri = parsed;
        return true;
    }

    // ---------------------------------------------------------------- message handlers
    // deviceId is "<pairing>/<aid>" (what the telemetry items carry), or the accessory's name when it is unique.

    [MessageHandler(Description = "Sets a thermostat's target temperature, in °C (deviceId: \"<pairing>/<aid>\" or its name). Kept within the range the thermostat accepts. It applies in Heat and Cool modes; in Auto mode use SetTemperatureRange. On an ecobee it sets a hold, which it keeps until the next schedule change.")]
    public Task SetTargetTemperature(string deviceId, double temperature) =>
        WriteNumberAsync(deviceId, "thermostat", "temperature_target", temperature, "target temperature");

    [MessageHandler(Description = "Sets a thermostat's mode: Off, Heat, Cool or Auto (deviceId: \"<pairing>/<aid>\" or its name).")]
    public Task SetThermostatMode(string deviceId, string mode)
    {
        var value = mode?.Trim().ToLowerInvariant() switch { "off" => 0, "heat" => 1, "cool" => 2, "auto" => 3, _ => -1 };
        if (value < 0)
        {
            PackageHost.WriteWarn("SetThermostatMode for '{0}' ignored: mode '{1}' is not one of Off, Heat, Cool, Auto", deviceId, mode ?? string.Empty);
            return Task.CompletedTask;
        }
        return WriteAsync(deviceId, "thermostat", "heating_cooling_target", JsonValue.Create(value), "mode");
    }

    [MessageHandler(Description = "Sets the two temperatures of a thermostat in Auto mode, in °C: it heats below heatBelow and cools above coolAbove (deviceId: \"<pairing>/<aid>\" or its name). The thermostat insists on a gap between them.")]
    public async Task SetTemperatureRange(string deviceId, double heatBelow, double coolAbove)
    {
        if (heatBelow >= coolAbove)
        {
            PackageHost.WriteWarn("SetTemperatureRange for '{0}' ignored: heatBelow ({1}) must be lower than coolAbove ({2})", deviceId, heatBelow, coolAbove);
            return;
        }
        // Raising the heating threshold above the current cooling one (or lowering the cooling one below the heating one)
        // is refused while the other still has its old value: move first the one that makes room.
        var currentCool = Locate(deviceId, "thermostat", "temperature_cooling_threshold", false)?.Number;
        if (currentCool is { } cool && heatBelow >= cool)
        {
            await WriteNumberAsync(deviceId, "thermostat", "temperature_cooling_threshold", coolAbove, "cooling threshold");
            await WriteNumberAsync(deviceId, "thermostat", "temperature_heating_threshold", heatBelow, "heating threshold");
        }
        else
        {
            await WriteNumberAsync(deviceId, "thermostat", "temperature_heating_threshold", heatBelow, "heating threshold");
            await WriteNumberAsync(deviceId, "thermostat", "temperature_cooling_threshold", coolAbove, "cooling threshold");
        }
    }

    [MessageHandler(Description = "Lets a thermostat's fan follow the equipment (auto = true) or holds it on (auto = false) (deviceId: \"<pairing>/<aid>\" or its name).")]
    public Task SetFanAuto(string deviceId, bool auto) =>
        WriteAsync(deviceId, "thermostat", "fan_state_target", JsonValue.Create(auto ? 1 : 0), "fan mode");

    [MessageHandler(Description = "Turns a HomeKit plug, switch or light on or off (deviceId: \"<pairing>/<aid>\" or its name).")]
    public Task SetPower(string deviceId, bool state) =>
        WriteAsync(deviceId, PlugService(deviceId), "on", JsonValue.Create(state), "power");

    [MessageHandler(Description = "Sets the brightness (0-100) of a dimmable HomeKit light (deviceId: \"<pairing>/<aid>\" or its name).")]
    public Task SetBrightness(string deviceId, int brightness) =>
        WriteAsync(deviceId, PlugService(deviceId), "brightness", JsonValue.Create(Math.Clamp(brightness, 0, 100)), "brightness");

    [MessageHandler(Description = "Writes any characteristic of a HomeKit accessory, for what the other handlers don't cover (deviceId: \"<pairing>/<aid>\" or its name; characteristic: its name as in the hap-gateway, e.g. \"temperature_units\"; json: the value as JSON, e.g. 1 or true or \"text\"). The gateway checks it against what the accessory accepts.")]
    public Task SetCharacteristic(string deviceId, string characteristic, string json)
    {
        JsonNode? value;
        try
        {
            value = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            PackageHost.WriteWarn("SetCharacteristic for '{0}' ignored, the value is not valid JSON: {1}", deviceId, ex.Message);
            return Task.CompletedTask;
        }
        return WriteAsync(deviceId, null, characteristic, value, characteristic);
    }

    // ---------------------------------------------------------------- writing

    /// <summary>The service holding on/brightness: outlet, switch or light bulb, whichever the accessory has.</summary>
    private string? PlugService(string deviceId)
    {
        lock (_gate)
        {
            var accessory = FindAccessory(deviceId, warn: false);
            return accessory == null ? null : new[] { "outlet", "switch", "lightbulb" }.FirstOrDefault(s => accessory.Service(s) != null);
        }
    }

    private Task WriteNumberAsync(string deviceId, string? service, string characteristic, double value, string what)
    {
        var target = Locate(deviceId, service, characteristic, true);
        if (target == null)
        {
            return Task.CompletedTask;
        }
        return WriteAsync(deviceId, service, characteristic, JsonValue.Create(Fit(value, target.Min, target.Max, target.Step)), what);
    }

    /// <summary>Clamps to the range and rounds to the step the accessory announces, which also removes float noise (22.499999).</summary>
    internal static double Fit(double value, double? min, double? max, double? step)
    {
        if (step is > 0)
        {
            var origin = min ?? 0;
            value = origin + Math.Round((value - origin) / step.Value) * step.Value;
        }
        if (min is { } low)
        {
            value = Math.Max(value, low);
        }
        if (max is { } high)
        {
            value = Math.Min(value, high);
        }
        return Math.Round(value, 3);
    }

    private async Task WriteAsync(string deviceId, string? service, string characteristic, JsonNode? value, string what)
    {
        var client = _client;
        var target = Locate(deviceId, service, characteristic, true);
        if (client == null || target == null)
        {
            return;
        }
        try
        {
            var written = await client.WriteAsync(target.Pairing, target.Aid, target.Iid, value, _cts?.Token ?? default);
            PackageHost.WriteInfo("{0}: {1} set", target.Accessory, what);
            ApplyWritten(target, written ?? value?.Deserialize<JsonElement>());
        }
        catch (GatewayException ex)
        {
            PackageHost.WriteWarn("{0}: {1} not set: {2}", target.Accessory, what, ex.Message);
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    private void ApplyWritten(Target target, JsonElement? written)
    {
        if (written is not { } value)
        {
            return;
        }
        lock (_gate)
        {
            if (_accessories.TryGetValue($"{target.Pairing}/{target.Aid}", out var accessory) && accessory.FindByIid(target.Iid) is { } characteristic)
            {
                characteristic.Value = value.Clone();
            }
        }
        PushAccessory($"{target.Pairing}/{target.Aid}");
    }

    private sealed record Target(string Pairing, long Aid, long Iid, string Accessory, double? Min, double? Max, double? Step, double? Number);

    /// <summary>Finds a characteristic by accessory, optionally service, and name. Null (and a warning) when there is none, or
    /// when it is not writable and <paramref name="forWrite"/> is set.</summary>
    private Target? Locate(string deviceId, string? service, string characteristic, bool forWrite)
    {
        lock (_gate)
        {
            var accessory = FindAccessory(deviceId, warn: true);
            if (accessory == null)
            {
                return null;
            }
            var candidates = service == null ? accessory.Services : accessory.Services.Where(s => s.Type == service).ToList();
            var found = candidates.Select(s => s.Find(characteristic)).FirstOrDefault(c => c != null);
            if (found == null)
            {
                PackageHost.WriteWarn("'{0}' has no '{1}' characteristic{2}", accessory.Name, characteristic, service == null ? string.Empty : $" in its {service} service");
                return null;
            }
            if (forWrite && !found.Writable)
            {
                PackageHost.WriteWarn("'{0}': '{1}' is read-only", accessory.Name, characteristic);
                return null;
            }
            return new Target(accessory.Pairing, accessory.Aid, found.Iid, accessory.Name, found.Min, found.Max, found.Step, found.AsNumber());
        }
    }

    // Callers hold _gate.
    private HkAccessory? FindAccessory(string deviceId, bool warn)
    {
        if (_accessories.TryGetValue(deviceId, out var accessory))
        {
            return accessory;
        }
        var byName = _accessories.Values.Where(a => string.Equals(a.Name, deviceId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byName.Count == 1)
        {
            return byName[0];
        }
        if (warn)
        {
            PackageHost.WriteWarn(byName.Count > 1
                ? "Several HomeKit accessories are named '{0}': use \"<pairing>/<aid>\" (the DeviceId of the telemetry item)"
                : "Unknown HomeKit accessory '{0}' - is it paired in the hap-gateway, and has the gateway reached it yet ?", deviceId);
        }
        return null;
    }

    // ---------------------------------------------------------------- the gateway connection

    private async Task RunAsync(GatewayClient client, CancellationToken cancellationToken)
    {
        var delay = FirstRetryDelay;
        string? lastProblem = null;
        var connected = false;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await RefreshAsync(client, cancellationToken);
                if (!connected || lastProblem != null)
                {
                    int known, represented;
                    lock (_gate)
                    {
                        known = _accessories.Count;
                        represented = _accessories.Values.Count(a => HomeKitItems.Build(a) != null);
                    }
                    PackageHost.WriteInfo("{0} the hap-gateway: {1} accessory(ies), {2} exposed as telemetry items",
                        connected ? "Connection back to" : "Connected to", known, represented);
                }
                connected = true;
                lastProblem = null;
                delay = FirstRetryDelay;

                using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var resync = ResyncAsync(client, session.Token);
                try
                {
                    await foreach (var change in client.StreamEventsAsync(session.Token))
                    {
                        ApplyEvent(change);
                    }
                    throw new GatewayException(0, "the gateway closed its event stream");
                }
                finally
                {
                    session.Cancel();
                    await resync;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Said once per outage: a gateway that is down for an hour must not fill the log.
                if (ex.Message != lastProblem)
                {
                    PackageHost.WriteError("hap-gateway: {0} - retrying", ex.Message);
                    lastProblem = ex.Message;
                }
            }

            try
            {
                await Task.Delay(delay, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxRetryDelay.TotalSeconds));
        }
    }

    /// <summary>While the event stream is open: reload the whole list every minute. This is what pushes quiet accessories
    /// again, and what notices a new pairing, a removed one, or an accessory that went unavailable (events carry values only).</summary>
    private async Task ResyncAsync(GatewayClient client, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(ResyncInterval, cancellationToken);
                try
                {
                    await RefreshAsync(client, cancellationToken);
                }
                catch (GatewayException ex)
                {
                    PackageHost.WriteWarn("hap-gateway: refresh failed: {0}", ex.Message);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the stream ended or we are shutting down
        }
    }

    private async Task RefreshAsync(GatewayClient client, CancellationToken cancellationToken) =>
        ApplyTree(await client.GetAccessoriesAsync(cancellationToken));

    private void ApplyTree(List<HkAccessory> accessories)
    {
        List<HkAccessory> removed;
        lock (_gate)
        {
            var fresh = accessories.ToDictionary(a => a.DeviceId);
            removed = _accessories.Values.Where(old => !fresh.ContainsKey(old.DeviceId)).ToList();
            _accessories.Clear();
            foreach (var (key, accessory) in fresh)
            {
                _accessories[key] = accessory;
            }
        }
        foreach (var gone in removed)
        {
            PackageHost.PurgeTelemetryItems(HomeKitItems.ItemName(gone));
        }
        if (removed.Count > 0)
        {
            PackageHost.WriteInfo("{0} HomeKit accessory(ies) gone from the gateway", removed.Count);
        }
        foreach (var accessory in accessories)
        {
            PushAccessory(accessory.DeviceId);
        }
    }

    private void ApplyEvent(GatewayEvent change)
    {
        var key = $"{change.Pairing}/{change.Aid}";
        lock (_gate)
        {
            if (!_accessories.TryGetValue(key, out var accessory) || accessory.FindByIid(change.Iid) is not { } characteristic)
            {
                return; // an accessory the next refresh will bring
            }
            characteristic.Value = change.Value;
        }
        PushAccessory(key);
    }

    private void PushAccessory(string key)
    {
        string name;
        object? item;
        lock (_gate)
        {
            if (!_accessories.TryGetValue(key, out var accessory))
            {
                return;
            }
            name = HomeKitItems.ItemName(accessory);
            item = HomeKitItems.Build(accessory);
        }
        if (item != null)
        {
            PackageHost.PushTelemetryItem(name, item, lifetime: TelemetryItemLifetimeSeconds);
        }
    }
}
