using System.Text.Json;
using System.Text.Json.Nodes;
using MQTTnet;
using OrbitMesh.Package;

namespace OrbitMesh.Zigbee2Mqtt;

/// <summary>
/// Brings the Zigbee devices of a Zigbee2MQTT bridge into OrbitMesh. Zigbee2MQTT owns the Zigbee adapter and the
/// pairing; this package only talks MQTT to its broker, so it never touches the serial port - the Edge can run it
/// anywhere that can reach the broker (typically the same device as the adapter).
///
/// Everything is driven by what Zigbee2MQTT publishes: <c>bridge/devices</c> (which devices exist and what they can do)
/// and one JSON state per device on <c>&lt;base&gt;/&lt;friendly name&gt;</c>. A device that can be switched
/// becomes a <see cref="PlugInformations"/> (or one <see cref="ChildOutletInformations"/> per gang for a multi-gang
/// switch), anything else a <see cref="SensorInformations"/>. Commands go back as JSON on <c>&lt;base&gt;/&lt;friendly name&gt;/set</c>.
/// </summary>
public sealed class Zigbee2MqttPackage : IPackage
{
    // A battery sensor can stay silent for hours, and the Server forgets telemetry across its own restarts - so the
    // last known state of every device is pushed again on this period, with a lifetime a few periods long: if the
    // package, the broker or Zigbee2MQTT goes away, the items expire instead of showing stale values forever.
    private static readonly TimeSpan ResyncInterval = TimeSpan.FromSeconds(60);
    private const int TelemetryItemLifetimeSeconds = 300;
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly Dictionary<string, ZigbeeDevice> _devicesByIeee = new();
    private readonly Dictionary<string, ZigbeeDevice> _devicesByName = new();
    private readonly Dictionary<string, Dictionary<string, JsonElement>> _stateByIeee = new();
    private readonly Dictionary<string, DateTime> _actionUtcByIeee = new();
    private readonly Dictionary<string, bool> _availabilityByName = new();
    private bool _bridgeOnline = true;

    private CancellationTokenSource? _cts;
    private IMqttClient? _client;
    private string _baseTopic = "zigbee2mqtt";

    public static void Main(string[] args) => PackageHost.Start<Zigbee2MqttPackage>(args);

    public void OnStart()
    {
        PackageHost.WriteInfo("Package starting - IsRunning: {0} - IsConnected: {1}", PackageHost.IsRunning, PackageHost.IsConnected);
        _baseTopic = (PackageHost.GetSettingValue<string>("BaseTopic") is { Length: > 0 } configured ? configured : "zigbee2mqtt").Trim('/');
        _cts = new CancellationTokenSource();
        _ = RunAsync(_cts.Token);
    }

    public void OnPreShutdown() => _cts?.Cancel();

    public void OnShutdown()
    {
        _client?.Dispose();
        _cts?.Dispose();
    }

    // ---------------------------------------------------------------- message handlers

    [MessageHandler(Description = "Turns a Zigbee switch/plug/light on or off (deviceId: its IEEE address, or its Zigbee2MQTT friendly name). On a multi-gang device, switches every gang - use SetChildPower for one.")]
    public Task SetPower(string deviceId, bool state)
    {
        var device = FindControllable(deviceId);
        if (device == null)
        {
            return Task.CompletedTask;
        }
        var payload = new JsonObject();
        foreach (var gang in device.Gangs)
        {
            payload[gang.StateProperty] = state ? "ON" : "OFF";
        }
        return PublishSetAsync(device, payload);
    }

    [MessageHandler(Description = "Inverts the state of a Zigbee switch/plug/light (deviceId: its IEEE address, or its Zigbee2MQTT friendly name). On a multi-gang device, toggles every gang.")]
    public Task TogglePower(string deviceId)
    {
        var device = FindControllable(deviceId);
        if (device == null)
        {
            return Task.CompletedTask;
        }
        var payload = new JsonObject();
        foreach (var gang in device.Gangs)
        {
            payload[gang.StateProperty] = "TOGGLE";
        }
        return PublishSetAsync(device, payload);
    }

    [MessageHandler(Description = "Turns one gang of a multi-gang Zigbee switch on or off (deviceId: IEEE address or friendly name of the device; childId: the gang's endpoint, e.g. \"l1\").")]
    public Task SetChildPower(string deviceId, string childId, bool state)
    {
        var device = FindControllable(deviceId);
        var gang = device?.Gangs.FirstOrDefault(g => string.Equals(g.Endpoint, childId, StringComparison.OrdinalIgnoreCase));
        if (device == null || gang == null)
        {
            if (device != null)
            {
                PackageHost.WriteWarn("Zigbee device '{0}' has no gang '{1}'", deviceId, childId);
            }
            return Task.CompletedTask;
        }
        return PublishSetAsync(device, new JsonObject { [gang.StateProperty] = state ? "ON" : "OFF" });
    }

    [MessageHandler(Description = "Sets the brightness (0-100) of a dimmable Zigbee light or dimmer (deviceId: IEEE address or friendly name). A brightness above 0 does not turn it on by itself on every device - call SetPower too if needed.")]
    public Task SetBrightness(string deviceId, int brightness)
    {
        var device = FindControllable(deviceId);
        var gang = device?.Gangs.FirstOrDefault(g => g.BrightnessProperty != null);
        if (device == null || gang == null)
        {
            if (device != null)
            {
                PackageHost.WriteWarn("Zigbee device '{0}' does not support brightness control", deviceId);
            }
            return Task.CompletedTask;
        }
        var value = (int)Math.Round(Math.Clamp(brightness, 0, 100) * gang.BrightnessMax / 100d);
        return PublishSetAsync(device, new JsonObject { [gang.BrightnessProperty!] = value });
    }

    [MessageHandler(Description = "Sends any JSON object to a Zigbee device's set topic, for what the other handlers don't cover - e.g. {\"color_temp\":300}, {\"occupied_heating_setpoint\":21}. deviceId: IEEE address or friendly name. See the device's page in Zigbee2MQTT for what it accepts.")]
    public Task SetState(string deviceId, string json)
    {
        var device = Find(deviceId);
        if (device == null)
        {
            return Task.CompletedTask;
        }
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            PackageHost.WriteWarn("SetState for '{0}' ignored, the payload is not valid JSON: {1}", deviceId, ex.Message);
            return Task.CompletedTask;
        }
        if (parsed is not JsonObject payload)
        {
            PackageHost.WriteWarn("SetState for '{0}' ignored, the payload must be a JSON object", deviceId);
            return Task.CompletedTask;
        }
        return PublishSetAsync(device, payload);
    }

    [MessageHandler(Description = "Lets new Zigbee devices pair for the given number of seconds (1-254), or stops pairing with 0. Then put the device in pairing mode - it appears here by itself once Zigbee2MQTT has interviewed it.")]
    public Task PermitJoin(int seconds) =>
        PublishAsync($"{_baseTopic}/bridge/request/permit_join", new JsonObject { ["time"] = Math.Clamp(seconds, 0, 254) }.ToJsonString());

    // ---------------------------------------------------------------- MQTT connection

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var client = new MqttClientFactory().CreateMqttClient();
            _client = client;
            client.ApplicationMessageReceivedAsync += OnMessageReceivedAsync;
            try
            {
                await ConnectAsync(client, cancellationToken);
                while (client.IsConnected && !cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(ResyncInterval, cancellationToken);
                    if (client.IsConnected)
                    {
                        PushAll();
                    }
                }
                if (!cancellationToken.IsCancellationRequested)
                {
                    PackageHost.WriteWarn("Connection to the MQTT broker lost, reconnecting");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                PackageHost.WriteError("MQTT broker unavailable: {0}", ex.Message);
            }
            finally
            {
                client.ApplicationMessageReceivedAsync -= OnMessageReceivedAsync;
                _client = null;
                client.Dispose();
            }

            try
            {
                await Task.Delay(ReconnectDelay, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ConnectAsync(IMqttClient client, CancellationToken cancellationToken)
    {
        var host = PackageHost.GetSettingValue<string>("MqttHost");
        PackageHost.TryGetSettingValue<int>("MqttPort", out var configuredPort, 1883);
        var port = configuredPort > 0 ? configuredPort : 1883;
        PackageHost.TryGetSettingValue<bool>("MqttUseTls", out var useTls, false);
        PackageHost.TryGetSettingValue<string>("MqttUsername", out var username, string.Empty);
        PackageHost.TryGetSettingValue<string>("MqttPassword", out var password, string.Empty);

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(host, port)
            .WithClientId($"orbitmesh-zigbee2mqtt-{Guid.NewGuid():N}"[..32])
            .WithCleanSession();
        if (!string.IsNullOrEmpty(username))
        {
            options = options.WithCredentials(username, password);
        }
        if (useTls)
        {
            options = options.WithTlsOptions(tls => tls.UseTls());
        }

        await client.ConnectAsync(options.Build(), cancellationToken);
        PackageHost.WriteInfo("Connected to the MQTT broker {0}:{1}", host!, port);

        // The device list and the availability are retained: they arrive right after this subscription.
        await client.SubscribeAsync(
            new MqttClientFactory().CreateSubscribeOptionsBuilder().WithTopicFilter($"{_baseTopic}/#").Build(),
            cancellationToken);
    }

    private Task OnMessageReceivedAsync(MqttApplicationMessageReceivedEventArgs e)
    {
        try
        {
            HandleMessage(e.ApplicationMessage.Topic, e.ApplicationMessage.ConvertPayloadToString());
        }
        catch (Exception ex)
        {
            PackageHost.WriteWarn("Ignored a message on '{0}': {1}", e.ApplicationMessage.Topic, ex.Message);
        }
        return Task.CompletedTask;
    }

    private async Task PublishAsync(string topic, string payload)
    {
        var client = _client;
        if (client is not { IsConnected: true })
        {
            PackageHost.WriteWarn("Not connected to the MQTT broker - '{0}' not sent", topic);
            return;
        }
        await client.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(topic).WithPayload(payload).Build());
    }

    private Task PublishSetAsync(ZigbeeDevice device, JsonObject payload) =>
        PublishAsync($"{_baseTopic}/{device.FriendlyName}/set", payload.ToJsonString());

    // ---------------------------------------------------------------- what Zigbee2MQTT publishes

    private void HandleMessage(string topic, string payload)
    {
        var prefix = _baseTopic + "/";
        if (!topic.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }
        var rest = topic[prefix.Length..];

        if (rest == "bridge/devices")
        {
            ApplyDeviceList(payload);
        }
        else if (rest == "bridge/state")
        {
            var online = ParseOnline(payload);
            lock (_gate)
            {
                _bridgeOnline = online;
            }
            PackageHost.WriteInfo("Zigbee2MQTT is {0}", online ? "online" : "offline");
        }
        else if (rest.StartsWith("bridge/", StringComparison.Ordinal) || rest.EndsWith("/set", StringComparison.Ordinal) || rest.EndsWith("/get", StringComparison.Ordinal))
        {
            // Other bridge topics, and our own commands echoed back by the broker (we subscribe to the whole base topic).
        }
        else if (rest.EndsWith("/availability", StringComparison.Ordinal))
        {
            var name = rest[..^"/availability".Length];
            ZigbeeDevice? device;
            lock (_gate)
            {
                _availabilityByName[name] = ParseOnline(payload);
                _devicesByName.TryGetValue(name, out device);
            }
            if (device != null)
            {
                PushDevice(device);
            }
        }
        else
        {
            ApplyDeviceState(rest, payload);
        }
    }

    private void ApplyDeviceList(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        var devices = new List<ZigbeeDevice>();
        var unsupported = 0;
        foreach (var entry in document.RootElement.EnumerateArray())
        {
            var device = ZigbeeDevice.TryParse(entry);
            if (device != null)
            {
                devices.Add(device);
            }
            else if (entry.TryGetProperty("type", out var type) && type.GetString() != "Coordinator")
            {
                unsupported++;
            }
        }

        List<ZigbeeDevice> removed;
        List<ZigbeeDevice> toRefresh;
        lock (_gate)
        {
            removed = _devicesByIeee.Values.Where(old => devices.All(d => d.Ieee != old.Ieee)).ToList();
            _devicesByIeee.Clear();
            _devicesByName.Clear();
            foreach (var device in devices)
            {
                _devicesByIeee[device.Ieee] = device;
                _devicesByName[device.FriendlyName] = device;
            }
            foreach (var gone in removed)
            {
                _stateByIeee.Remove(gone.Ieee);
                _actionUtcByIeee.Remove(gone.Ieee);
            }
            // Zigbee2MQTT doesn't always have a state for a switch yet: ask for it rather than wait for the next change.
            toRefresh = devices.Where(d => d.IsControllable && !_stateByIeee.ContainsKey(d.Ieee)).ToList();
        }

        foreach (var gone in removed)
        {
            foreach (var name in ZigbeeItems.ItemNames(gone))
            {
                PackageHost.PurgeTelemetryItems(name);
            }
        }
        PackageHost.WriteInfo("{0} Zigbee device(s) known{1}", devices.Count, unsupported > 0 ? $", {unsupported} not supported by Zigbee2MQTT (ignored)" : string.Empty);

        foreach (var device in toRefresh)
        {
            var getPayload = new JsonObject();
            foreach (var gang in device.Gangs)
            {
                getPayload[gang.StateProperty] = string.Empty;
            }
            _ = PublishAsync($"{_baseTopic}/{device.FriendlyName}/get", getPayload.ToJsonString());
        }
        PushAll();
    }

    private void ApplyDeviceState(string friendlyName, string payload)
    {
        if (payload.Length == 0 || payload[0] != '{')
        {
            return;
        }
        ZigbeeDevice? device;
        lock (_gate)
        {
            if (!_devicesByName.TryGetValue(friendlyName, out device))
            {
                return;
            }
            if (!_stateByIeee.TryGetValue(device.Ieee, out var state))
            {
                _stateByIeee[device.Ieee] = state = new Dictionary<string, JsonElement>();
            }
            using var document = JsonDocument.Parse(payload);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                // Zigbee2MQTT sends the changed values, and most of the time the whole cached state - merging covers both.
                state[property.Name] = property.Value.Clone();
            }
            if (document.RootElement.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String && action.GetString() is { Length: > 0 })
            {
                _actionUtcByIeee[device.Ieee] = DateTime.UtcNow;
            }
        }
        PushDevice(device);
    }

    // ---------------------------------------------------------------- telemetry

    private void PushAll()
    {
        List<ZigbeeDevice> devices;
        lock (_gate)
        {
            devices = _devicesByIeee.Values.ToList();
        }
        foreach (var device in devices)
        {
            PushDevice(device);
        }
    }

    private void PushDevice(ZigbeeDevice device)
    {
        List<(string Name, object Value)> items;
        lock (_gate)
        {
            if (!_bridgeOnline || !_stateByIeee.TryGetValue(device.Ieee, out var state))
            {
                return;
            }
            // No availability reported (the feature is off in Zigbee2MQTT) means we have no reason to call it offline.
            var available = !_availabilityByName.TryGetValue(device.FriendlyName, out var online) || online;
            DateTime? actionUtc = _actionUtcByIeee.TryGetValue(device.Ieee, out var at) ? at : null;
            items = ZigbeeItems.Build(device, state, available, actionUtc).ToList();
        }
        foreach (var (name, value) in items)
        {
            PackageHost.PushTelemetryItem(name, value, lifetime: TelemetryItemLifetimeSeconds);
        }
    }

    private static bool ParseOnline(string payload)
    {
        var text = payload.Trim();
        if (text.StartsWith('{'))
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.TryGetProperty("state", out var state) && state.GetString() == "online";
        }
        return text == "online";
    }

    // ---------------------------------------------------------------- lookups

    private ZigbeeDevice? Find(string deviceId)
    {
        lock (_gate)
        {
            if (_devicesByIeee.TryGetValue(deviceId, out var device) || _devicesByName.TryGetValue(deviceId, out device))
            {
                return device;
            }
        }
        PackageHost.WriteWarn("Unknown Zigbee device '{0}' - is it known to Zigbee2MQTT yet ?", deviceId);
        return null;
    }

    private ZigbeeDevice? FindControllable(string deviceId)
    {
        var device = Find(deviceId);
        if (device != null && !device.IsControllable)
        {
            PackageHost.WriteWarn("Zigbee device '{0}' ({1}) has nothing to switch - it is a sensor", deviceId, device.FriendlyName);
            return null;
        }
        return device;
    }
}
