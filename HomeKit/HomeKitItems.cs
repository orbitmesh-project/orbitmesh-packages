namespace OrbitMesh.HomeKit;

/// <summary>Turns an accessory (its services and last known values) into the telemetry item to push. Pure - no I/O - so
/// it can be exercised without a gateway.</summary>
internal static class HomeKitItems
{
    /// <summary>Name of the telemetry item of an accessory - stable for as long as the pairing keeps its name.</summary>
    public static string ItemName(HkAccessory accessory) => $"HomeKit-{accessory.Pairing}-{accessory.Aid}";

    private static readonly string[] PlugServices = ["outlet", "switch", "lightbulb"];

    private static readonly string[] SensorServices =
    [
        "temperature_sensor", "humidity_sensor", "light_sensor", "carbon_dioxide_sensor", "contact_sensor",
        "occupancy_sensor", "motion_sensor", "leak_sensor", "smoke_sensor",
    ];

    /// <summary>A <see cref="ThermostatInformations"/>, <see cref="PlugInformations"/> or <see cref="SensorInformations"/>
    /// depending on what the accessory is, or null for an accessory this package has no representation for (a camera, a lock...).</summary>
    public static object? Build(HkAccessory accessory)
    {
        if (accessory.Service("thermostat") is { } thermostat)
        {
            return BuildThermostat(accessory, thermostat);
        }
        if (PlugServices.Select(accessory.Service).FirstOrDefault(s => s != null) is { } plug)
        {
            return BuildPlug(accessory, plug);
        }
        if (SensorServices.Any(s => accessory.Service(s) != null))
        {
            return BuildSensor(accessory);
        }
        return null;
    }

    // ---------------------------------------------------------------- thermostat

    private static ThermostatInformations BuildThermostat(HkAccessory accessory, HkService thermostat)
    {
        var target = thermostat.Find("temperature_target");
        var fanTarget = thermostat.Find("fan_state_target")?.AsInt();
        var fanCurrent = thermostat.Find("fan_state_current")?.AsInt();
        return new ThermostatInformations
        {
            DeviceId = accessory.DeviceId,
            Alias = accessory.Name,
            Vendor = accessory.Manufacturer,
            Model = accessory.Model,
            FirmwareVersion = accessory.Firmware,
            Available = accessory.Available,
            Mode = thermostat.Find("heating_cooling_target")?.AsInt() switch { 0 => "Off", 1 => "Heat", 2 => "Cool", 3 => "Auto", _ => string.Empty },
            State = thermostat.Find("heating_cooling_current")?.AsInt() switch { 0 => "Idle", 1 => "Heating", 2 => "Cooling", _ => string.Empty },
            CurrentTemperature = thermostat.Find("temperature_current")?.AsNumber(),
            TargetTemperature = target?.AsNumber(),
            MinTargetTemperature = target?.Min,
            MaxTargetTemperature = target?.Max,
            HeatingThreshold = thermostat.Find("temperature_heating_threshold")?.AsNumber(),
            CoolingThreshold = thermostat.Find("temperature_cooling_threshold")?.AsNumber(),
            Humidity = thermostat.Find("relative_humidity_current")?.AsNumber(),
            TargetHumidity = thermostat.Find("relative_humidity_target")?.AsNumber(),
            FanAuto = fanTarget is null ? null : fanTarget == 1,
            FanRunning = fanCurrent is null ? null : fanCurrent == 2,
            Occupancy = accessory.Service("occupancy_sensor")?.Find("occupancy_detected")?.AsBool(),
            Motion = accessory.Service("motion_sensor")?.Find("motion_detected")?.AsBool(),
            DisplayUnit = thermostat.Find("temperature_units")?.AsInt() switch { 0 => "Celsius", 1 => "Fahrenheit", _ => null },
            Attributes = VendorAttributes(accessory),
        };
    }

    // ---------------------------------------------------------------- plug / light

    private static PlugInformations BuildPlug(HkAccessory accessory, HkService service)
    {
        var brightness = service.Find("brightness");
        return new PlugInformations
        {
            DeviceId = accessory.DeviceId,
            Alias = accessory.Name,
            Vendor = accessory.Manufacturer,
            Model = accessory.Model,
            FirmwareVersion = accessory.Firmware,
            Available = accessory.Available,
            DeviceType = service.Type == "outlet" ? "Plug" : service.Type == "lightbulb" && brightness != null ? "Dimmer" : "WallSwitch",
            IsOn = service.Find("on")?.AsBool() ?? false,
            Brightness = brightness?.AsInt() is { } level ? Math.Clamp(level, 0, 100) : null,
        };
    }

    // ---------------------------------------------------------------- sensors

    private static SensorInformations BuildSensor(HkAccessory accessory)
    {
        var battery = accessory.Service("battery_service");
        // HomeKit: contact_state 0 = contact detected (closed), 1 = not detected (open).
        var contact = accessory.Service("contact_sensor")?.Find("contact_state")?.AsInt();
        // The low-battery flag sits on the battery service, and on every sensor service too: any of them being low counts.
        var lowBattery = accessory.Services.Select(s => s.Find("status_lo_batt")?.AsInt()).Where(v => v != null).ToList();
        return new SensorInformations
        {
            DeviceId = accessory.DeviceId,
            Alias = accessory.Name,
            Vendor = accessory.Manufacturer,
            Model = accessory.Model,
            FirmwareVersion = accessory.Firmware,
            Available = accessory.Available,
            Battery = battery?.Find("battery_level")?.AsInt(),
            LowBattery = lowBattery.Count == 0 ? null : lowBattery.Any(v => v != 0),
            Charging = battery?.Find("charging_state")?.AsInt() is { } charging ? charging == 1 : null,
            Temperature = accessory.Service("temperature_sensor")?.Find("temperature_current")?.AsNumber(),
            Humidity = accessory.Service("humidity_sensor")?.Find("relative_humidity_current")?.AsNumber(),
            Illuminance = accessory.Service("light_sensor")?.Find("light_level_current")?.AsNumber(),
            Co2 = accessory.Service("carbon_dioxide_sensor")?.Find("carbon_dioxide_level")?.AsNumber(),
            Contact = contact is null ? null : contact == 0,
            Occupancy = accessory.Service("occupancy_sensor")?.Find("occupancy_detected")?.AsBool(),
            Motion = accessory.Service("motion_sensor")?.Find("motion_detected")?.AsBool(),
            WaterLeak = accessory.Service("leak_sensor")?.Find("leak_detected")?.AsBool(),
            Smoke = accessory.Service("smoke_sensor")?.Find("smoke_detected")?.AsBool(),
            Attributes = VendorAttributes(accessory),
        };
    }

    /// <summary>The vendor-specific readings (<c>vendor_ecobee_*</c>...), by characteristic name. Binary and write-only
    /// ones are left out, and so are those whose name is only a UUID - nobody could use them without the vendor's documentation.</summary>
    private static Dictionary<string, object?> VendorAttributes(HkAccessory accessory)
    {
        var attributes = new Dictionary<string, object?>();
        foreach (var characteristic in accessory.Services.SelectMany(s => s.Characteristics))
        {
            if (characteristic.Type.StartsWith("vendor_", StringComparison.Ordinal)
                && characteristic.Readable && characteristic.HasValue
                && characteristic.Format is not ("tlv8" or "data"))
            {
                attributes[characteristic.Type] = characteristic.AsScalar();
            }
        }
        return attributes;
    }
}
