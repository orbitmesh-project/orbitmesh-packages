using System.Text.Json;

namespace OrbitMesh.HomeKit.Tests;

/// <summary>Accessory trees in the shape of the hap-gateway's <c>GET /v1/accessories</c>, reduced to what the package reads.
/// The thermostat and the remote sensor mirror a real ecobee (ids, ranges and values included).</summary>
internal static class Fixtures
{
    public const string Ecobee = """
    [
      {
        "pairing": "ecobee", "available": true, "aid": 1,
        "name": "Mon Ecobee", "manufacturer": "ecobee Inc.", "model": "EB-STATE5", "serial_number": "521786541043", "firmware_revision": "4.8.70908",
        "services": [
          { "iid": 1, "type": "accessory_information", "primary": false, "characteristics": [
            { "iid": 6, "type": "identify", "value": null, "readable": false, "writable": true, "format": "bool" } ] },
          { "iid": 16, "type": "thermostat", "primary": true, "characteristics": [
            { "iid": 17, "type": "heating_cooling_current", "value": 0, "readable": true, "writable": false, "format": "uint8", "min": 0, "max": 2, "step": 1 },
            { "iid": 18, "type": "heating_cooling_target", "value": 1, "readable": true, "writable": true, "format": "uint8", "min": 0, "max": 3, "step": 1 },
            { "iid": 19, "type": "temperature_current", "value": 22.1, "unit": "celsius", "readable": true, "writable": false, "format": "float", "min": 0, "max": 40, "step": 0.1 },
            { "iid": 20, "type": "temperature_target", "value": 22.0, "unit": "celsius", "readable": true, "writable": true, "format": "float", "min": 7.2, "max": 33.3, "step": 0.1 },
            { "iid": 21, "type": "temperature_units", "value": 0, "readable": true, "writable": true, "format": "uint8", "min": 0, "max": 1, "step": 1 },
            { "iid": 22, "type": "temperature_cooling_threshold", "value": 26.5, "unit": "celsius", "readable": true, "writable": true, "format": "float", "min": 18.3, "max": 33.3, "step": 0.1 },
            { "iid": 23, "type": "temperature_heating_threshold", "value": 21.1, "unit": "celsius", "readable": true, "writable": true, "format": "float", "min": 7.2, "max": 26.1, "step": 0.1 },
            { "iid": 24, "type": "relative_humidity_current", "value": 44.0, "readable": true, "writable": false, "format": "float" },
            { "iid": 25, "type": "relative_humidity_target", "value": 36.0, "readable": true, "writable": true, "format": "float", "min": 20, "max": 50, "step": 1 },
            { "iid": 75, "type": "fan_state_target", "value": 1, "readable": true, "writable": true, "format": "uint8", "min": 0, "max": 1, "step": 1 },
            { "iid": 76, "type": "fan_state_current", "value": 0, "readable": true, "writable": false, "format": "uint8", "min": 0, "max": 2, "step": 1 },
            { "iid": 33, "type": "vendor_ecobee_current_mode", "value": 1, "readable": true, "writable": true, "format": "uint8" },
            { "iid": 40, "type": "vendor_ecobee_set_hold_schedule", "value": null, "readable": false, "writable": true, "format": "data" },
            { "iid": 49, "type": "vendor_ecobee_equipment_running", "value": 0, "readable": true, "writable": false, "format": "uint8" },
            { "iid": 90, "type": "vendor_ecobee_binary_blob", "value": "AAEC", "readable": true, "writable": false, "format": "tlv8" },
            { "iid": 91, "type": "5E1A2B3C-0000-1000-8000-0026BB765291", "value": 5, "readable": true, "writable": false, "format": "uint8" } ] },
          { "iid": 56, "type": "motion_sensor", "primary": false, "characteristics": [
            { "iid": 66, "type": "motion_detected", "value": false, "readable": true, "writable": false, "format": "bool" } ] },
          { "iid": 57, "type": "occupancy_sensor", "primary": false, "characteristics": [
            { "iid": 65, "type": "occupancy_detected", "value": 1, "readable": true, "writable": false, "format": "uint8" },
            { "iid": 68, "type": "vendor_ecobee_occupancy_last_activation", "value": 119, "unit": "seconds", "readable": true, "writable": false, "format": "uint32" } ] },
          { "iid": 240, "type": "data_stream_transport_management", "primary": false, "characteristics": [] }
        ]
      },
      {
        "pairing": "ecobee", "available": true, "aid": 4297546316,
        "name": "Salle a manger", "manufacturer": "ecobee Inc.", "model": "EBERS41", "firmware_revision": "1.0.0",
        "services": [
          { "iid": 192, "type": "battery_service", "primary": false, "characteristics": [
            { "iid": 193, "type": "charging_state", "value": 2, "readable": true, "writable": false, "format": "uint8" },
            { "iid": 194, "type": "battery_level", "value": 87, "unit": "percentage", "readable": true, "writable": false, "format": "uint8" },
            { "iid": 195, "type": "status_lo_batt", "value": 0, "readable": true, "writable": false, "format": "uint8" } ] },
          { "iid": 208, "type": "temperature_sensor", "primary": false, "characteristics": [
            { "iid": 209, "type": "temperature_current", "value": 22.4, "unit": "celsius", "readable": true, "writable": false, "format": "float" },
            { "iid": 212, "type": "status_lo_batt", "value": 0, "readable": true, "writable": false, "format": "uint8" } ] },
          { "iid": 57, "type": "occupancy_sensor", "primary": false, "characteristics": [
            { "iid": 65, "type": "occupancy_detected", "value": 0, "readable": true, "writable": false, "format": "uint8" },
            { "iid": 68, "type": "vendor_ecobee_occupancy_last_activation", "value": 70, "readable": true, "writable": false, "format": "uint32" } ] },
          { "iid": 56, "type": "motion_sensor", "primary": false, "characteristics": [
            { "iid": 66, "type": "motion_detected", "value": true, "readable": true, "writable": false, "format": "bool" } ] }
        ]
      }
    ]
    """;

    public static List<HkAccessory> Parse(string json) =>
        JsonDocument.Parse(json).RootElement.EnumerateArray().Select(HkAccessory.TryParse).OfType<HkAccessory>().ToList();

    public static HkAccessory Thermostat() => Parse(Ecobee)[0];

    public static HkAccessory RemoteSensor() => Parse(Ecobee)[1];

    /// <summary>A single accessory with one service holding the given characteristics, as <c>(type, value-json, writable)</c>.</summary>
    public static HkAccessory Single(string serviceType, params (string Type, string ValueJson, bool Writable)[] characteristics)
    {
        var chars = string.Join(",", characteristics.Select((c, i) =>
            $$"""{ "iid": {{i + 10}}, "type": "{{c.Type}}", "value": {{c.ValueJson}}, "readable": true, "writable": {{(c.Writable ? "true" : "false")}}, "format": "uint8" }"""));
        return Parse($$"""
        [ { "pairing": "home", "aid": 7, "name": "Thing", "manufacturer": "Acme", "model": "X1",
            "services": [ { "iid": 5, "type": "{{serviceType}}", "primary": true, "characteristics": [ {{chars}} ] } ] } ]
        """)[0];
    }
}
