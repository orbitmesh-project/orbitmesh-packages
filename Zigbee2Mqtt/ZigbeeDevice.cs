using System.Text.Json;

namespace OrbitMesh.Zigbee2Mqtt;

/// <summary>One controllable on/off channel of a device: the whole of a plug, or one gang of a multi-gang switch.</summary>
/// <param name="Endpoint">Zigbee2MQTT endpoint name (<c>l1</c>, <c>l2</c>...) - null when the device has a single,
/// unnamed channel.</param>
/// <param name="StateProperty">The key to set/read in the device's JSON (<c>state</c>, <c>state_l1</c>...).</param>
/// <param name="BrightnessProperty">The key for brightness, null when the channel is not dimmable.</param>
/// <param name="BrightnessMax">The brightness value that means 100 % (254 for most devices).</param>
internal sealed record Gang(string? Endpoint, bool IsLight, string StateProperty, string? BrightnessProperty, int BrightnessMax);

/// <summary>What the <c>bridge/devices</c> list says about one device, reduced to what this package needs.</summary>
internal sealed class ZigbeeDevice
{
    public required string Ieee { get; init; }

    public required string FriendlyName { get; init; }

    public string Vendor { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string? Firmware { get; init; }

    /// <summary>The on/off channels the device exposes. Empty for a sensor or a button.</summary>
    public IReadOnlyList<Gang> Gangs { get; init; } = [];

    public bool IsControllable => Gangs.Count > 0;

    /// <summary>A multi-gang device is reported as one item per gang rather than as a single plug.</summary>
    public bool IsMultiGang => Gangs.Count > 1;

    /// <summary>Parses one entry of <c>bridge/devices</c>. Returns null for what can't be used: the coordinator, a
    /// disabled device, or one Zigbee2MQTT doesn't support (no definition, so nothing to know about its values).</summary>
    public static ZigbeeDevice? TryParse(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || Str(entry, "type") == "Coordinator")
        {
            return null;
        }
        if (entry.TryGetProperty("disabled", out var disabled) && disabled.ValueKind == JsonValueKind.True)
        {
            return null;
        }
        var ieee = Str(entry, "ieee_address");
        var name = Str(entry, "friendly_name");
        if (string.IsNullOrEmpty(ieee) || string.IsNullOrEmpty(name)
            || !entry.TryGetProperty("definition", out var definition) || definition.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var gangs = new List<Gang>();
        if (definition.TryGetProperty("exposes", out var exposes) && exposes.ValueKind == JsonValueKind.Array)
        {
            foreach (var expose in exposes.EnumerateArray())
            {
                var gang = TryParseGang(expose);
                if (gang != null)
                {
                    gangs.Add(gang);
                }
            }
        }

        return new ZigbeeDevice
        {
            Ieee = ieee,
            FriendlyName = name,
            Vendor = Str(definition, "vendor") ?? string.Empty,
            Model = Str(definition, "model") ?? string.Empty,
            Description = Str(definition, "description") ?? string.Empty,
            Firmware = Str(entry, "software_build_id") ?? Str(entry, "date_code"),
            Gangs = gangs,
        };
    }

    private static Gang? TryParseGang(JsonElement expose)
    {
        var type = Str(expose, "type");
        if (type is not ("switch" or "light")
            || !expose.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? stateProperty = null;
        string? brightnessProperty = null;
        var brightnessMax = 254;
        foreach (var feature in features.EnumerateArray())
        {
            switch (Str(feature, "name"))
            {
                case "state":
                    stateProperty = Str(feature, "property");
                    break;
                case "brightness":
                    brightnessProperty = Str(feature, "property");
                    if (feature.TryGetProperty("value_max", out var max) && max.TryGetInt32(out var parsedMax) && parsedMax > 0)
                    {
                        brightnessMax = parsedMax;
                    }
                    break;
            }
        }

        return string.IsNullOrEmpty(stateProperty)
            ? null
            : new Gang(Str(expose, "endpoint"), type == "light", stateProperty, brightnessProperty, brightnessMax);
    }

    private static string? Str(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
