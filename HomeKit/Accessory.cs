using System.Text.Json;

namespace OrbitMesh.HomeKit;

/// <summary>One characteristic of a HomeKit accessory, as the hap-gateway reports it (<c>type</c> is the readable name,
/// e.g. <c>temperature_target</c>; a vendor characteristic nobody has named keeps its UUID).</summary>
internal sealed class HkCharacteristic
{
    public required long Iid { get; init; }

    public required string Type { get; init; }

    public string Format { get; init; } = string.Empty;

    public bool Readable { get; init; }

    public bool Writable { get; init; }

    public double? Min { get; init; }

    public double? Max { get; init; }

    public double? Step { get; init; }

    /// <summary>The last known value; <see cref="JsonValueKind.Undefined"/> or Null when there is none (write-only, or not read yet).</summary>
    public JsonElement Value { get; set; }

    public bool HasValue => Value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    public double? AsNumber() => Value.ValueKind switch
    {
        JsonValueKind.Number => Value.GetDouble(),
        JsonValueKind.True => 1,
        JsonValueKind.False => 0,
        _ => null,
    };

    public int? AsInt() => AsNumber() is { } number ? (int)Math.Round(number) : null;

    /// <summary>HomeKit booleans arrive as true/false or as 0/1 depending on the accessory.</summary>
    public bool? AsBool() => Value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => Value.GetDouble() != 0,
        _ => null,
    };

    /// <summary>The value as a plain .NET scalar, for telemetry attributes. Null for what has no sensible scalar form.</summary>
    public object? AsScalar() => Value.ValueKind switch
    {
        JsonValueKind.String => Value.GetString(),
        JsonValueKind.Number => Value.TryGetInt64(out var integer) ? (object)integer : Value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };
}

internal sealed class HkService
{
    public required long Iid { get; init; }

    /// <summary>Readable name (<c>thermostat</c>, <c>temperature_sensor</c>, <c>outlet</c>...).</summary>
    public required string Type { get; init; }

    public List<HkCharacteristic> Characteristics { get; } = [];

    public HkCharacteristic? Find(string type) =>
        Characteristics.FirstOrDefault(c => string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One accessory of one pairing: a thermostat, a remote sensor, a plug... An ecobee pairing is four of them.</summary>
internal sealed class HkAccessory
{
    public required string Pairing { get; init; }

    /// <summary>HomeKit accessory id. Can be large (an ecobee's remote sensors have ids around 4 billion).</summary>
    public required long Aid { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Manufacturer { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public string? Firmware { get; init; }

    /// <summary>False when the gateway has lost the connection to the pairing: the values are the last known ones.</summary>
    public bool Available { get; init; } = true;

    public List<HkService> Services { get; } = [];

    /// <summary>The <c>deviceId</c> of the telemetry item and of the message handlers: <c>&lt;pairing&gt;/&lt;aid&gt;</c>.</summary>
    public string DeviceId => $"{Pairing}/{Aid}";

    public HkService? Service(string type) =>
        Services.FirstOrDefault(s => string.Equals(s.Type, type, StringComparison.OrdinalIgnoreCase));

    public HkCharacteristic? FindByIid(long iid) =>
        Services.SelectMany(s => s.Characteristics).FirstOrDefault(c => c.Iid == iid);

    /// <summary>Parses one entry of the gateway's <c>GET /v1/accessories</c>. Null when it is not the expected shape.</summary>
    public static HkAccessory? TryParse(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object
            || Str(entry, "pairing") is not { Length: > 0 } pairing
            || !entry.TryGetProperty("aid", out var aid) || !aid.TryGetInt64(out var aidValue))
        {
            return null;
        }

        var accessory = new HkAccessory
        {
            Pairing = pairing,
            Aid = aidValue,
            Name = Str(entry, "name") ?? $"Accessory {aidValue}",
            Manufacturer = Str(entry, "manufacturer") ?? string.Empty,
            Model = Str(entry, "model") ?? string.Empty,
            Firmware = Str(entry, "firmware_revision"),
            Available = !entry.TryGetProperty("available", out var available) || available.ValueKind != JsonValueKind.False,
        };

        if (entry.TryGetProperty("services", out var services) && services.ValueKind == JsonValueKind.Array)
        {
            foreach (var serviceEntry in services.EnumerateArray())
            {
                if (serviceEntry.ValueKind != JsonValueKind.Object || Str(serviceEntry, "type") is not { } serviceType
                    || !serviceEntry.TryGetProperty("iid", out var serviceIid) || !serviceIid.TryGetInt64(out var serviceIidValue))
                {
                    continue;
                }
                var service = new HkService { Iid = serviceIidValue, Type = serviceType };
                if (serviceEntry.TryGetProperty("characteristics", out var characteristics) && characteristics.ValueKind == JsonValueKind.Array)
                {
                    foreach (var characteristicEntry in characteristics.EnumerateArray())
                    {
                        if (ParseCharacteristic(characteristicEntry) is { } characteristic)
                        {
                            service.Characteristics.Add(characteristic);
                        }
                    }
                }
                accessory.Services.Add(service);
            }
        }
        return accessory;
    }

    private static HkCharacteristic? ParseCharacteristic(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || Str(entry, "type") is not { } type
            || !entry.TryGetProperty("iid", out var iid) || !iid.TryGetInt64(out var iidValue))
        {
            return null;
        }
        return new HkCharacteristic
        {
            Iid = iidValue,
            Type = type,
            Format = Str(entry, "format") ?? string.Empty,
            Readable = Flag(entry, "readable"),
            Writable = Flag(entry, "writable"),
            Min = Num(entry, "min"),
            Max = Num(entry, "max"),
            Step = Num(entry, "step"),
            Value = entry.TryGetProperty("value", out var value) ? value.Clone() : default,
        };
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Num(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
