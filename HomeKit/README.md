# OrbitMesh.HomeKit

Brings HomeKit accessories into OrbitMesh - an ecobee thermostat and its remote sensors, plugs, lights, sensors - through a
`hap-gateway`. No Apple device, no developer account, no cloud.

- NuGet: `OrbitMesh.HomeKit`
- Depends on `OrbitMesh.Common` (see the main `orbitmesh` repo). Nothing else.
- **Stateless.** The `hap-gateway` is the HomeKit controller: it holds the pairings (the keys) and talks to the accessories on
  your LAN. This package keeps no key and no state: it calls the gateway's HTTP API with an API key. Losing the Edge that runs
  it loses nothing, and any Edge that can reach the gateway can run it.

```
HomeKit accessory <-(LAN, HAP)-> hap-gateway <-(HTTP + API key)-> this package (run by an Edge) -> Server -> Console / Kiosk
```

`hap-gateway` is a separate, standalone project (a container with an HTTP API and an admin UI, MIT licensed), usable without
OrbitMesh. Pairing an accessory - typing its 8-digit setup code - is done there, in its **Network** tab; this package never pairs.

## Set up

1. Run the `hap-gateway` where it can see your accessories on the LAN (host networking), and pair them in its UI.
   An accessory that is still paired to another controller (Home Assistant, Apple Home) must be removed from it first - a
   HomeKit accessory has one controller at a time, or a limited number.
2. In the gateway's **Access** tab, create an API key for this package with the scopes **`accessories:read`** and
   **`accessories:write`** - and nothing else (not `pairings:*`: this package has no use for them). You can restrict the key
   to the pairings it should see. The secret (`hapgw_...`) is shown once.
3. Assign this package to an Edge and fill in the two settings below.

The gateway has no TLS of its own: the key travels in clear on your network unless you put a reverse proxy with HTTPS in
front of it (then use an `https://` `GatewayUrl`).

## What an accessory becomes

Every accessory of every pairing becomes one telemetry item, named `HomeKit-<pairing>-<aid>`, whose `DeviceId` is
`<pairing>/<aid>` (e.g. `ecobee/1`): the pairing's name in the gateway and the accessory's id in it. An ecobee pairing is four
accessories: the thermostat, and one per remote sensor. What an accessory is comes from the HomeKit services it exposes, so a
new model needs no code change here.

| The accessory has | Telemetry item type | Notes |
|---|---|---|
| a `thermostat` service | `ThermostatInformations` | `Mode` (Off/Heat/Cool/Auto), `State` (Idle/Heating/Cooling), `CurrentTemperature`, `TargetTemperature` and its `Min`/`MaxTargetTemperature`, `HeatingThreshold`/`CoolingThreshold` (Auto mode), `Humidity`, `TargetHumidity`, `FanAuto`, `FanRunning`, `Occupancy`, `Motion`, `DisplayUnit`, and in `Attributes` the vendor readings (an ecobee: `vendor_ecobee_current_mode`, `vendor_ecobee_equipment_running`...). |
| an `outlet`, `switch` or `lightbulb` | `PlugInformations` | `IsOn`, `Brightness` (0-100, bulbs that dim), `DeviceType` (`Plug`, `WallSwitch` or `Dimmer`). Same shape as the TPLinkSmartHome and Zigbee2Mqtt items, so the kiosk drives it as it does theirs. |
| temperature, humidity, light, CO2, contact, occupancy, motion, leak or smoke sensors | `SensorInformations` | `Temperature`, `Humidity`, `Illuminance`, `Co2`, `Contact` (true = closed), `Occupancy`, `Motion`, `WaterLeak`, `Smoke`, `Battery`, `LowBattery`, `Charging`, plus the vendor readings in `Attributes`. Same shape as the Zigbee2Mqtt item. |
| anything else (cameras, locks, speakers...) | nothing | Not represented yet. |

Temperatures are always in **°C**: HomeKit speaks Celsius whatever the thermostat displays (`DisplayUnit` only tells which one
its own screen shows).

Items are pushed on every change (the gateway pushes them as the accessory reports them) and again every 60 seconds, with a
5 minute lifetime: if the package or the gateway goes away, the values expire instead of staying on screen. `Available` is
false when the gateway has lost its connection to the accessory (the values are then the last known ones); it is noticed
within a minute.

## Message handlers

`deviceId` is the `DeviceId` of the telemetry item (`<pairing>/<aid>`), or the accessory's name when it is unique.

- `SetTargetTemperature(deviceId, temperature)` - setpoint in °C, kept within the range the thermostat accepts and rounded to
  its step. Applies in Heat and Cool modes. **On an ecobee this creates a hold**: the thermostat keeps that temperature until
  its next scheduled change (or until you resume the schedule on the device).
- `SetThermostatMode(deviceId, mode)` - `Off`, `Heat`, `Cool` or `Auto`.
- `SetTemperatureRange(deviceId, heatBelow, coolAbove)` - the two temperatures of Auto mode, in °C.
- `SetFanAuto(deviceId, auto)` - the fan follows the equipment (`true`) or is held on (`false`).
- `SetPower(deviceId, state)` - plug, switch or light on/off.
- `SetBrightness(deviceId, brightness)` - 0-100, dimmable lights.
- `SetCharacteristic(deviceId, characteristic, json)` - any other writable characteristic, by its name in the gateway (see
  `GET /v1/accessories` there), the value as JSON: e.g. `temperature_units`, `1`. The gateway checks it against what the
  accessory accepts, and a refusal is written to the package's log.

A command the gateway or the accessory refuses (out of range, read-only, accessory unreachable) is logged as a warning with the
reason; nothing is retried.

## Settings

| Name | Type | Required | Description |
|---|---|---|---|
| `GatewayUrl` | String | yes (default `http://localhost:8480`) | Address of the hap-gateway, e.g. `http://192.168.1.20:8480`. A path prefix behind a reverse proxy is kept. |
| `ApiKey` | Password | yes | The gateway's API key (`hapgw_...`) with the scopes `accessories:read` and `accessories:write`. |

## Limits of this first version

- Pairing, unpairing and everything about the gateway itself is done in the gateway, not from OrbitMesh.
- The ecobee's own programming (schedules, comfort profiles, holds with a duration, `vendor_ecobee_set_hold_schedule`) is not
  wrapped in a handler: `SetCharacteristic` reaches the plain characteristics, nothing more. Their readings are in `Attributes`.
- Lights are on/off and brightness only (no colour, no colour temperature yet); locks, covers, fans and cameras are not
  represented.
- "HomeKit" is a trademark of Apple Inc.; this package is not affiliated with or endorsed by Apple.

See [CHANGELOG.md](CHANGELOG.md) for version history, and the repo root [README.md](../README.md) for how to build and
publish this package.
