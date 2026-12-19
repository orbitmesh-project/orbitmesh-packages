using OrbitMesh.Package;

namespace OrbitMesh.Zigbee2Mqtt;

// The shapes below are deliberately the same as TPLinkSmartHome's PlugInformations/ChildOutletInformations: the kiosk
// recognises a switch by the trailing segment of the telemetry item's type name and drives it with the SetPower/
// SetBrightness/SetChildPower handlers, so a Zigbee switch shows up there with no change on the kiosk side.

/// <summary>A Zigbee switch, plug, relay or light that has a single on/off state (a multi-gang switch is reported as
/// one <see cref="ChildOutletInformations"/> per gang instead). Unlike a sensor, it can be controlled.</summary>
[TelemetryItem]
public class PlugInformations
{
    /// <summary>The device's IEEE address (e.g. <c>0x00158d0001a2b3c4</c>) - stable across renames, and what the message
    /// handlers expect as <c>deviceId</c>.</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>The device's Zigbee2MQTT friendly name.</summary>
    public string Alias { get; set; } = string.Empty;

    public string Vendor { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    /// <summary><c>Plug</c>, <c>WallSwitch</c> or <c>Dimmer</c> - a best guess from what the device exposes and how
    /// Zigbee2MQTT describes it, used by the kiosk to pick an icon.</summary>
    public string DeviceType { get; set; } = string.Empty;

    public string? FirmwareVersion { get; set; }

    public bool IsOn { get; set; }

    /// <summary>0-100, null for anything that is not dimmable.</summary>
    public int? Brightness { get; set; }

    /// <summary>False when Zigbee2MQTT reports the device as offline (availability must be enabled in Zigbee2MQTT,
    /// otherwise this stays true).</summary>
    public bool Available { get; set; } = true;

    /// <summary>Signal quality of the link to the device, 0-255.</summary>
    public int? LinkQuality { get; set; }

    // Only on devices with a power meter - null otherwise, so a plain switch never shows a consumption figure.
    public double? PowerWatts { get; set; }

    public double? VoltageVolts { get; set; }

    public double? CurrentAmps { get; set; }

    /// <summary>Total energy counted by the device, in kWh.</summary>
    public double? EnergyKilowattHours { get; set; }
}

/// <summary>One gang of a multi-gang Zigbee switch or relay (e.g. a two-button wall switch).</summary>
[TelemetryItem]
public sealed class ChildOutletInformations
{
    /// <summary>The IEEE address of the physical device - the <c>deviceId</c> the message handlers expect.</summary>
    public string ParentDeviceId { get; set; } = string.Empty;

    /// <summary>The Zigbee2MQTT endpoint name of the gang (<c>l1</c>, <c>l2</c>, ...).</summary>
    public string ChildId { get; set; } = string.Empty;

    public string Alias { get; set; } = string.Empty;

    public bool IsOn { get; set; }

    public bool Available { get; set; } = true;
}

/// <summary>A Zigbee sensor or button. Every measurement is null when the device doesn't report it; whatever else the
/// device reports (and isn't listed here) is in <see cref="Attributes"/>.</summary>
[TelemetryItem]
public sealed class SensorInformations
{
    /// <summary>The device's IEEE address.</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>The device's Zigbee2MQTT friendly name.</summary>
    public string Alias { get; set; } = string.Empty;

    public string Vendor { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public string? FirmwareVersion { get; set; }

    /// <summary>False when Zigbee2MQTT reports the device as offline (availability must be enabled in Zigbee2MQTT,
    /// otherwise this stays true).</summary>
    public bool Available { get; set; } = true;

    /// <summary>Signal quality of the link to the device, 0-255.</summary>
    public int? LinkQuality { get; set; }

    /// <summary>Battery level in percent, null for a mains-powered device.</summary>
    public int? Battery { get; set; }

    /// <summary>Degrees Celsius.</summary>
    public double? Temperature { get; set; }

    /// <summary>Relative humidity, in percent.</summary>
    public double? Humidity { get; set; }

    /// <summary>Atmospheric pressure, in hPa.</summary>
    public double? Pressure { get; set; }

    /// <summary>Ambient light, in lux.</summary>
    public double? Illuminance { get; set; }

    /// <summary>CO2 concentration, in ppm.</summary>
    public double? Co2 { get; set; }

    /// <summary>Door/window sensor: true when closed, false when open.</summary>
    public bool? Contact { get; set; }

    /// <summary>Motion/presence sensor: true while something is detected.</summary>
    public bool? Occupancy { get; set; }

    public bool? WaterLeak { get; set; }

    public bool? Smoke { get; set; }

    /// <summary>For a button/remote: the last action it reported (<c>single</c>, <c>double</c>, <c>hold</c>, ...), null
    /// until it has been pressed.</summary>
    public string? Action { get; set; }

    /// <summary>When <see cref="Action"/> was last reported.</summary>
    public DateTime? ActionUtc { get; set; }

    /// <summary>Every other value the device reports, as Zigbee2MQTT names them (scalars only - nested values come as
    /// their raw JSON text).</summary>
    public Dictionary<string, object?> Attributes { get; set; } = new();
}
