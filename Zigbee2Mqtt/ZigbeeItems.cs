using System.Text.Json;

namespace OrbitMesh.Zigbee2Mqtt;

/// <summary>Turns a device's definition plus its last known state (the merged JSON Zigbee2MQTT publishes on the device's
/// topic) into the telemetry items to push. Pure - no I/O - so it can be exercised without a broker.</summary>
internal static class ZigbeeItems
{
    // Reported values the SensorInformations fields cover - everything else goes to Attributes.
    private static readonly HashSet<string> SensorKnownKeys = new(StringComparer.Ordinal)
    {
        "linkquality", "battery", "temperature", "humidity", "pressure", "illuminance", "illuminance_lux", "co2",
        "contact", "occupancy", "presence", "water_leak", "smoke", "action",
    };

    /// <summary>The names of the telemetry items <see cref="Build"/> produces for a device - used to purge them when the
    /// device disappears from Zigbee2MQTT.</summary>
    public static IEnumerable<string> ItemNames(ZigbeeDevice device)
    {
        if (device.IsMultiGang)
        {
            foreach (var gang in device.Gangs)
            {
                yield return ChildItemName(device, gang);
            }
        }
        else
        {
            yield return ItemName(device);
        }
    }

    public static string ItemName(ZigbeeDevice device) => $"Zigbee-{device.Ieee}";

    public static string ChildItemName(ZigbeeDevice device, Gang gang) => $"Zigbee-{device.Ieee}-{gang.Endpoint ?? "main"}";

    /// <summary>The items for one device. A controllable device with no state yet produces nothing (its on/off state
    /// would be a guess); a sensor with no state yet produces nothing either.</summary>
    /// <param name="actionUtc">When the device last reported a button action, kept by the caller as the state itself
    /// only carries the action's name.</param>
    public static IEnumerable<(string Name, object Value)> Build(
        ZigbeeDevice device, IReadOnlyDictionary<string, JsonElement> state, bool available, DateTime? actionUtc)
    {
        if (state.Count == 0)
        {
            yield break;
        }

        if (!device.IsControllable)
        {
            yield return (ItemName(device), BuildSensor(device, state, available, actionUtc));
            yield break;
        }

        if (device.IsMultiGang)
        {
            foreach (var gang in device.Gangs)
            {
                if (!state.ContainsKey(gang.StateProperty))
                {
                    continue;
                }
                yield return (ChildItemName(device, gang), new ChildOutletInformations
                {
                    ParentDeviceId = device.Ieee,
                    ChildId = gang.Endpoint ?? string.Empty,
                    Alias = gang.Endpoint == null ? device.FriendlyName : $"{device.FriendlyName} {gang.Endpoint}",
                    IsOn = IsOn(state, gang.StateProperty),
                    Available = available,
                });
            }
            yield break;
        }

        var single = device.Gangs[0];
        if (state.ContainsKey(single.StateProperty))
        {
            yield return (ItemName(device), BuildPlug(device, single, state, available));
        }
    }

    private static PlugInformations BuildPlug(ZigbeeDevice device, Gang gang, IReadOnlyDictionary<string, JsonElement> state, bool available)
    {
        int? brightness = null;
        if (gang.BrightnessProperty != null && Number(state, gang.BrightnessProperty) is { } raw)
        {
            brightness = (int)Math.Clamp(Math.Round(raw * 100d / gang.BrightnessMax), 0, 100);
        }

        return new PlugInformations
        {
            DeviceId = device.Ieee,
            Alias = device.FriendlyName,
            Vendor = device.Vendor,
            Model = device.Model,
            DeviceType = gang.BrightnessProperty != null ? "Dimmer" : LooksLikePlug(device) ? "Plug" : "WallSwitch",
            FirmwareVersion = device.Firmware,
            IsOn = IsOn(state, gang.StateProperty),
            Brightness = brightness,
            Available = available,
            LinkQuality = Integer(state, "linkquality"),
            PowerWatts = Number(state, "power"),
            VoltageVolts = Number(state, "voltage"),
            CurrentAmps = Number(state, "current"),
            EnergyKilowattHours = Number(state, "energy"),
        };
    }

    private static SensorInformations BuildSensor(ZigbeeDevice device, IReadOnlyDictionary<string, JsonElement> state, bool available, DateTime? actionUtc)
    {
        var action = Text(state, "action");
        var attributes = new Dictionary<string, object?>();
        foreach (var (key, value) in state)
        {
            if (!SensorKnownKeys.Contains(key))
            {
                attributes[key] = ToScalar(value);
            }
        }

        return new SensorInformations
        {
            DeviceId = device.Ieee,
            Alias = device.FriendlyName,
            Vendor = device.Vendor,
            Model = device.Model,
            FirmwareVersion = device.Firmware,
            Available = available,
            LinkQuality = Integer(state, "linkquality"),
            Battery = Integer(state, "battery"),
            Temperature = Number(state, "temperature"),
            Humidity = Number(state, "humidity"),
            Pressure = Number(state, "pressure"),
            Illuminance = Number(state, "illuminance_lux") ?? Number(state, "illuminance"),
            Co2 = Number(state, "co2"),
            Contact = Boolean(state, "contact"),
            Occupancy = Boolean(state, "occupancy") ?? Boolean(state, "presence"),
            WaterLeak = Boolean(state, "water_leak"),
            Smoke = Boolean(state, "smoke"),
            // Zigbee2MQTT sends an empty action once the press is over - that's "no current action", not a press.
            Action = string.IsNullOrEmpty(action) ? null : action,
            ActionUtc = string.IsNullOrEmpty(action) ? null : actionUtc,
            Attributes = attributes,
        };
    }

    // Zigbee2MQTT describes a plug in its own words ("Smart plug", "Socket", "Outlet"); nothing in the expose list tells
    // a plug from a wall switch - both are just a "switch" with a state.
    private static bool LooksLikePlug(ZigbeeDevice device) =>
        device.Description.Contains("plug", StringComparison.OrdinalIgnoreCase)
        || device.Description.Contains("socket", StringComparison.OrdinalIgnoreCase)
        || device.Description.Contains("outlet", StringComparison.OrdinalIgnoreCase);

    private static bool IsOn(IReadOnlyDictionary<string, JsonElement> state, string property) =>
        state.TryGetValue(property, out var value)
        && (value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), "ON", StringComparison.OrdinalIgnoreCase)));

    private static double? Number(IReadOnlyDictionary<string, JsonElement> state, string key) =>
        state.TryGetValue(key, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.Number => value.GetDouble(),
                JsonValueKind.String when double.TryParse(value.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            }
            : null;

    private static int? Integer(IReadOnlyDictionary<string, JsonElement> state, string key) =>
        Number(state, key) is { } number ? (int)Math.Round(number) : null;

    private static bool? Boolean(IReadOnlyDictionary<string, JsonElement> state, string key) =>
        state.TryGetValue(key, out var value)
            ? value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null }
            : null;

    private static string? Text(IReadOnlyDictionary<string, JsonElement> state, string key) =>
        state.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static object? ToScalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? integer : value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };
}
