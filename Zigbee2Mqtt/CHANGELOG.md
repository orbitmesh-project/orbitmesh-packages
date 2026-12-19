# Changelog - OrbitMesh.Zigbee2Mqtt

Format: [Keep a Changelog](https://keepachangelog.com/). Version matches `<Version>` in
`OrbitMesh.Zigbee2Mqtt.csproj`, which is what gets published (see the repo root
[README.md](../README.md#publishing)).

## [Unreleased]

## [1.0.0] - 2026-12-19

### Added

- First version: Zigbee switches, plugs, lights and sensors from a Zigbee2MQTT bridge, over MQTT.
- Telemetry items `PlugInformations` (same shape as TPLinkSmartHome's, so the kiosk drives it as is),
  `ChildOutletInformations` (one per gang of a multi-gang switch) and `SensorInformations`.
- Message handlers `SetPower`, `TogglePower`, `SetChildPower`, `SetBrightness`, `SetState` and `PermitJoin`.
