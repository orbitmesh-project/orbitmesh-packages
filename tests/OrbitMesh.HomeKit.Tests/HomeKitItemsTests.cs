namespace OrbitMesh.HomeKit.Tests;

public class HomeKitItemsTests
{
    [Fact]
    public void An_ecobee_thermostat_becomes_a_ThermostatInformations()
    {
        var item = Assert.IsType<ThermostatInformations>(HomeKitItems.Build(Fixtures.Thermostat()));

        Assert.Equal("ecobee/1", item.DeviceId);
        Assert.Equal("Mon Ecobee", item.Alias);
        Assert.Equal("ecobee Inc.", item.Vendor);
        Assert.Equal("EB-STATE5", item.Model);
        Assert.Equal("4.8.70908", item.FirmwareVersion);
        Assert.True(item.Available);
        Assert.Equal("Heat", item.Mode);
        Assert.Equal("Idle", item.State);
        Assert.Equal(22.1, item.CurrentTemperature);
        Assert.Equal(22.0, item.TargetTemperature);
        Assert.Equal(7.2, item.MinTargetTemperature);
        Assert.Equal(33.3, item.MaxTargetTemperature);
        Assert.Equal(21.1, item.HeatingThreshold);
        Assert.Equal(26.5, item.CoolingThreshold);
        Assert.Equal(44.0, item.Humidity);
        Assert.Equal(36.0, item.TargetHumidity);
        Assert.True(item.FanAuto);
        Assert.False(item.FanRunning);
        Assert.True(item.Occupancy);
        Assert.False(item.Motion);
        Assert.Equal("Celsius", item.DisplayUnit);
    }

    [Theory]
    [InlineData(0, "Off")]
    [InlineData(1, "Heat")]
    [InlineData(2, "Cool")]
    [InlineData(3, "Auto")]
    [InlineData(9, "")]
    public void The_thermostat_mode_is_named(int raw, string expected)
    {
        var accessory = Fixtures.Thermostat();
        accessory.FindByIid(18)!.Value = System.Text.Json.JsonDocument.Parse(raw.ToString()).RootElement;
        Assert.Equal(expected, Assert.IsType<ThermostatInformations>(HomeKitItems.Build(accessory)).Mode);
    }

    [Theory]
    [InlineData(0, "Idle")]
    [InlineData(1, "Heating")]
    [InlineData(2, "Cooling")]
    public void What_the_thermostat_is_doing_is_named(int raw, string expected)
    {
        var accessory = Fixtures.Thermostat();
        accessory.FindByIid(17)!.Value = System.Text.Json.JsonDocument.Parse(raw.ToString()).RootElement;
        Assert.Equal(expected, Assert.IsType<ThermostatInformations>(HomeKitItems.Build(accessory)).State);
    }

    [Fact]
    public void Vendor_readings_are_kept_but_not_write_only_binary_or_unnamed_ones()
    {
        var item = Assert.IsType<ThermostatInformations>(HomeKitItems.Build(Fixtures.Thermostat()));

        Assert.Equal(1L, item.Attributes["vendor_ecobee_current_mode"]);
        Assert.Equal(0L, item.Attributes["vendor_ecobee_equipment_running"]);
        Assert.Equal(119L, item.Attributes["vendor_ecobee_occupancy_last_activation"]);
        Assert.DoesNotContain("vendor_ecobee_set_hold_schedule", item.Attributes.Keys); // write-only
        Assert.DoesNotContain("vendor_ecobee_binary_blob", item.Attributes.Keys);       // tlv8
        Assert.DoesNotContain("5E1A2B3C-0000-1000-8000-0026BB765291", item.Attributes.Keys); // nobody can tell what it is
    }

    [Fact]
    public void A_remote_sensor_becomes_a_SensorInformations_and_its_large_accessory_id_survives()
    {
        var accessory = Fixtures.RemoteSensor();
        Assert.Equal(4297546316, accessory.Aid); // beyond Int32
        Assert.Equal("HomeKit-ecobee-4297546316", HomeKitItems.ItemName(accessory));

        var item = Assert.IsType<SensorInformations>(HomeKitItems.Build(accessory));
        Assert.Equal("ecobee/4297546316", item.DeviceId);
        Assert.Equal("Salle a manger", item.Alias);
        Assert.Equal(22.4, item.Temperature);
        Assert.Equal(87, item.Battery);
        Assert.False(item.LowBattery);
        Assert.False(item.Charging); // charging_state 2 = not chargeable
        Assert.False(item.Occupancy);
        Assert.True(item.Motion);
        Assert.Null(item.Humidity);
        Assert.Null(item.Contact);
        Assert.Equal(70L, item.Attributes["vendor_ecobee_occupancy_last_activation"]);
    }

    [Fact]
    public void Low_battery_on_any_service_counts()
    {
        var accessory = Fixtures.RemoteSensor();
        accessory.FindByIid(212)!.Value = System.Text.Json.JsonDocument.Parse("1").RootElement;
        Assert.True(Assert.IsType<SensorInformations>(HomeKitItems.Build(accessory)).LowBattery);
    }

    [Theory]
    [InlineData("0", true)]   // contact detected = closed
    [InlineData("1", false)]
    public void A_contact_sensor_reports_closed_as_true(string raw, bool closed)
    {
        var item = Assert.IsType<SensorInformations>(HomeKitItems.Build(Fixtures.Single("contact_sensor", ("contact_state", raw, false))));
        Assert.Equal(closed, item.Contact);
    }

    [Fact]
    public void Leak_smoke_light_humidity_and_co2_sensors_are_read()
    {
        Assert.True(Assert.IsType<SensorInformations>(HomeKitItems.Build(Fixtures.Single("leak_sensor", ("leak_detected", "1", false)))).WaterLeak);
        Assert.True(Assert.IsType<SensorInformations>(HomeKitItems.Build(Fixtures.Single("smoke_sensor", ("smoke_detected", "1", false)))).Smoke);
        Assert.Equal(120.5, Assert.IsType<SensorInformations>(HomeKitItems.Build(Fixtures.Single("light_sensor", ("light_level_current", "120.5", false)))).Illuminance);
        Assert.Equal(48.0, Assert.IsType<SensorInformations>(HomeKitItems.Build(Fixtures.Single("humidity_sensor", ("relative_humidity_current", "48.0", false)))).Humidity);
        Assert.Equal(612.0, Assert.IsType<SensorInformations>(HomeKitItems.Build(Fixtures.Single("carbon_dioxide_sensor", ("carbon_dioxide_level", "612", false)))).Co2);
    }

    [Fact]
    public void An_outlet_is_a_Plug_and_a_dimmable_bulb_a_Dimmer()
    {
        var plug = Assert.IsType<PlugInformations>(HomeKitItems.Build(Fixtures.Single("outlet", ("on", "true", true))));
        Assert.Equal("Plug", plug.DeviceType);
        Assert.True(plug.IsOn);
        Assert.Null(plug.Brightness);

        var bulb = Assert.IsType<PlugInformations>(HomeKitItems.Build(Fixtures.Single("lightbulb", ("on", "0", true), ("brightness", "65", true))));
        Assert.Equal("Dimmer", bulb.DeviceType);
        Assert.False(bulb.IsOn); // 0 as well as false means off
        Assert.Equal(65, bulb.Brightness);

        var wall = Assert.IsType<PlugInformations>(HomeKitItems.Build(Fixtures.Single("switch", ("on", "true", true))));
        Assert.Equal("WallSwitch", wall.DeviceType);
    }

    [Fact]
    public void An_accessory_the_package_has_no_representation_for_gives_nothing()
    {
        Assert.Null(HomeKitItems.Build(Fixtures.Single("camera_stream_management", ("active", "1", true))));
    }

    [Fact]
    public void An_unavailable_accessory_keeps_its_last_values_and_says_so()
    {
        var json = Fixtures.Ecobee.Replace("\"available\": true, \"aid\": 1,", "\"available\": false, \"aid\": 1,");
        var item = Assert.IsType<ThermostatInformations>(HomeKitItems.Build(Fixtures.Parse(json)[0]));
        Assert.False(item.Available);
        Assert.Equal(22.1, item.CurrentTemperature);
    }
}
