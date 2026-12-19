# OrbitMesh.Zigbee2Mqtt

Brings Zigbee sensors and switches into OrbitMesh through a [Zigbee2MQTT](https://www.zigbee2mqtt.io) bridge.

- NuGet: `OrbitMesh.Zigbee2Mqtt`
- Depends on `OrbitMesh.Common` (see the main `orbitmesh` repo) and [MQTTnet](https://github.com/dotnet/MQTTnet).
- Zigbee2MQTT owns the Zigbee adapter and the pairing; this package only talks MQTT to its broker. It never opens the
  serial port, so the Edge running it does not need any access to the adapter - only to the broker.

```
Zigbee adapter (USB / HAT) -> Zigbee2MQTT + Mosquitto -> this package (run by an Edge) -> Server -> Console / Kiosk
```

## Set up the bridge

On the device the adapter is plugged into (e.g. the kiosk):

1. Find the adapter's stable path: `ls /dev/serial/by-id/` (prefer it to `/dev/ttyUSB0`, which can change). Put the
   adapter on a USB extension cable if it sits in a USB 3 port - USB 3 interferes with 2.4 GHz.
2. Install Mosquitto and Zigbee2MQTT (Docker or systemd - see the Zigbee2MQTT documentation). In its
   `configuration.yaml`:

   ```yaml
   mqtt:
     base_topic: zigbee2mqtt
     server: mqtt://localhost:1883
   serial:
     port: /dev/serial/by-id/usb-...      # the path from step 1
     # adapter: ember | zstack | deconz | ...   (depends on the adapter)
   availability:
     enabled: true                        # optional: lets devices show as offline
   ```
3. Assign this package to the Edge and fill in the settings below. To pair a device, call `PermitJoin` (from the
   Console), then put the device in pairing mode - it shows up here by itself once Zigbee2MQTT has interviewed it.

## What a device becomes

What a device can do is read from the device list Zigbee2MQTT publishes (`bridge/devices`), so a new model needs no code
change here. Telemetry items are named `Zigbee-<IEEE address>` (`Zigbee-<IEEE address>-<gang>` for a gang of a
multi-gang switch).

| Zigbee2MQTT exposes | Telemetry item type | Notes |
|---|---|---|
| a `switch` or `light` with a state (plug, relay, wall switch, bulb, dimmer) | `PlugInformations` | `IsOn`, `Brightness` (0-100, dimmable only), and `PowerWatts`/`VoltageVolts`/`CurrentAmps`/`EnergyKilowattHours` when the device has a power meter. `DeviceType` is `Dimmer`, `Plug` or `WallSwitch` - plug vs. wall switch is a guess from Zigbee2MQTT's description of the device. |
| several of those on one device (e.g. a 2-gang switch) | one `ChildOutletInformations` per gang | `ParentDeviceId` is the device, `ChildId` the gang (`l1`, `l2`...). |
| anything else (sensors, buttons) | `SensorInformations` | `Temperature`, `Humidity`, `Pressure`, `Illuminance`, `Co2`, `Contact` (true = closed), `Occupancy`, `WaterLeak`, `Smoke`, `Battery`, `LinkQuality`, and `Action`/`ActionUtc` for a button. Anything else the device reports is in `Attributes`. |

`PlugInformations` and `ChildOutletInformations` have the same shape as the ones the TPLinkSmartHome package publishes,
so the kiosk shows and drives a Zigbee switch like a Kasa one - no change on the kiosk side. A `SensorInformations` is
not shown by the kiosk yet.

Items are pushed on every change and again every 60 seconds with a 5 minute lifetime: if the package, the broker or
Zigbee2MQTT goes away, the values expire instead of staying on screen. `Available` is false when Zigbee2MQTT reports
the device offline (needs `availability` enabled in Zigbee2MQTT).

## Message handlers

`deviceId` is the device's IEEE address (what the telemetry items carry), or its Zigbee2MQTT friendly name.

- `SetPower(deviceId, state)` - on/off. On a multi-gang device, every gang.
- `TogglePower(deviceId)` - inverts the state.
- `SetChildPower(deviceId, childId, state)` - one gang of a multi-gang switch (`childId` is `l1`, `l2`...).
- `SetBrightness(deviceId, brightness)` - 0-100, dimmable devices only.
- `SetState(deviceId, json)` - sends any JSON object to the device's `set` topic, for what the others don't cover
  (`{"color_temp":300}`, `{"occupied_heating_setpoint":21}`...).
- `PermitJoin(seconds)` - allows pairing for 1-254 seconds, 0 stops it.

## Settings

| Name | Type | Required | Description |
|---|---|---|---|
| `MqttHost` | String | yes (default `localhost`) | Host name or IP address of the MQTT broker. |
| `MqttPort` | Int32 | no (default `1883`) | Broker port (`8883` for TLS). |
| `MqttUseTls` | Boolean | no (default `false`) | Connect over TLS. |
| `MqttUsername` | String | no | Broker user. Leave it and `MqttPassword` empty for an anonymous broker. |
| `MqttPassword` | Password | no | Paired with `MqttUsername`. |
| `BaseTopic` | String | no (default `zigbee2mqtt`) | Zigbee2MQTT's `mqtt.base_topic`. |

## Limits of this first version

- Nothing about the bridge itself is managed here (renaming devices, removing them, OTA updates, the network map): use
  Zigbee2MQTT's own frontend for that.
- A device Zigbee2MQTT does not support (no definition) is ignored, with a count in the log.
- Plug and wall switch can't be told apart from what a device exposes, only from its description.

See [CHANGELOG.md](CHANGELOG.md) for version history, and the repo root [README.md](../README.md) for how to build and
publish this package.
