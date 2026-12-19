using OrbitMesh.Package;

namespace OrbitMesh.HomeKit;

// SensorInformations and PlugInformations keep the shapes of the Zigbee2Mqtt and TPLinkSmartHome packages of the same
// name: the kiosk recognises a telemetry item by the trailing segment of its type name, so a HomeKit plug or sensor
// shows up like theirs. DeviceId is "<pairing>/<aid>", which is what the message handlers expect.

/// <summary>A HomeKit thermostat (an ecobee, for instance).</summary>
[TelemetryItem]
public sealed class ThermostatInformations
{
    /// <summary><c>&lt;pairing&gt;/&lt;aid&gt;</c>: the pairing's name in the hap-gateway, and the accessory's id in it.</summary>
    public string DeviceId { get; set; } = string.Empty;

    public string Alias { get; set; } = string.Empty;

    public string Vendor { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public string? FirmwareVersion { get; set; }

    /// <summary>False when the gateway has lost the connection to the accessory: the other values are then the last known ones.</summary>
    public bool Available { get; set; } = true;

    /// <summary>What the thermostat is asked to do: <c>Off</c>, <c>Heat</c>, <c>Cool</c> or <c>Auto</c>.</summary>
    public string Mode { get; set; } = string.Empty;

    /// <summary>What it is doing right now: <c>Idle</c>, <c>Heating</c> or <c>Cooling</c>.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Measured temperature, in °C (HomeKit always speaks Celsius, whatever the thermostat displays).</summary>
    public double? CurrentTemperature { get; set; }

    /// <summary>Setpoint in °C (used in Heat and Cool modes).</summary>
    public double? TargetTemperature { get; set; }

    /// <summary>Lowest and highest setpoint the thermostat accepts, in °C.</summary>
    public double? MinTargetTemperature { get; set; }

    public double? MaxTargetTemperature { get; set; }

    /// <summary>In Auto mode: heat below this temperature, in °C.</summary>
    public double? HeatingThreshold { get; set; }

    /// <summary>In Auto mode: cool above this temperature, in °C.</summary>
    public double? CoolingThreshold { get; set; }

    /// <summary>Relative humidity, %.</summary>
    public double? Humidity { get; set; }

    public double? TargetHumidity { get; set; }

    /// <summary>True when the fan follows the equipment, false when it is held on.</summary>
    public bool? FanAuto { get; set; }

    public bool? FanRunning { get; set; }

    public bool? Occupancy { get; set; }

    public bool? Motion { get; set; }

    /// <summary>Which unit the thermostat shows on its own screen (<c>Celsius</c> or <c>Fahrenheit</c>). Values above stay in °C.</summary>
    public string? DisplayUnit { get; set; }

    /// <summary>The vendor-specific readings of the accessory (for an ecobee: <c>vendor_ecobee_current_mode</c>, <c>vendor_ecobee_equipment_running</c>...), by characteristic name.</summary>
    public Dictionary<string, object?> Attributes { get; set; } = new();
}

/// <summary>A HomeKit sensor: temperature, humidity, occupancy/motion, contact, light, leak, smoke, CO2 - whatever the accessory has.</summary>
[TelemetryItem]
public sealed class SensorInformations
{
    public string DeviceId { get; set; } = string.Empty;

    public string Alias { get; set; } = string.Empty;

    public string Vendor { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public string? FirmwareVersion { get; set; }

    public bool Available { get; set; } = true;

    /// <summary>Battery level, %.</summary>
    public int? Battery { get; set; }

    public bool? LowBattery { get; set; }

    public bool? Charging { get; set; }

    /// <summary>°C.</summary>
    public double? Temperature { get; set; }

    /// <summary>Relative humidity, %.</summary>
    public double? Humidity { get; set; }

    /// <summary>Lux.</summary>
    public double? Illuminance { get; set; }

    public double? Co2 { get; set; }

    /// <summary>True = closed (HomeKit's "contact detected").</summary>
    public bool? Contact { get; set; }

    public bool? Occupancy { get; set; }

    public bool? Motion { get; set; }

    public bool? WaterLeak { get; set; }

    public bool? Smoke { get; set; }

    public Dictionary<string, object?> Attributes { get; set; } = new();
}

/// <summary>A HomeKit switch, outlet or light bulb with a single on/off state.</summary>
[TelemetryItem]
public sealed class PlugInformations
{
    public string DeviceId { get; set; } = string.Empty;

    public string Alias { get; set; } = string.Empty;

    public string Vendor { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    /// <summary><c>Plug</c> (outlet), <c>WallSwitch</c> or <c>Dimmer</c> (light bulb), used by the kiosk to pick an icon.</summary>
    public string DeviceType { get; set; } = string.Empty;

    public string? FirmwareVersion { get; set; }

    public bool IsOn { get; set; }

    /// <summary>0-100, null for anything that is not dimmable.</summary>
    public int? Brightness { get; set; }

    public bool Available { get; set; } = true;
}
