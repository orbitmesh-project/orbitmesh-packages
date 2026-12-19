# Changelog - OrbitMesh.HomeKit

Format: [Keep a Changelog](https://keepachangelog.com/). Version matches `<Version>` in
`OrbitMesh.HomeKit.csproj`, which is what gets published (see the repo root
[README.md](../README.md#publishing)).

## [Unreleased]

## [1.0.3] - 2026-12-19

### Added

- A successful connection to the gateway is now logged ("Connected to the hap-gateway: 4 accessory(ies), 4 exposed as
  telemetry items"), and again when it comes back after a failure. Until now only failures were logged, so a package
  that worked looked the same as one that did nothing.
- The package has an icon, shown in the Console and in the NuGet feed.

## [1.0.2]

### Fixed

- A TLS failure caused by the certificate (untrusted authority, wrong host name, expired) was explained as "the gateway
  speaks plain HTTP, use http://". It now says the certificate is not accepted by the machine running the package, and that
  the authority that signed it must be in that machine's trust store. The plain-HTTP hint stays for the other handshake failures.

## [1.0.1]

### Fixed

- A failed connection to the gateway was logged as "The SSL connection could not be established, see inner exception"
  and nothing more. The log now carries the inner reasons, and for a failed TLS handshake says what it usually is: the
  hap-gateway speaks plain HTTP, so `GatewayUrl` must be `http://...` unless a reverse proxy terminates TLS in front of it.

## [1.0.0]

### Added

- First version: HomeKit accessories (an ecobee thermostat and its remote sensors, plugs, lights, sensors...) through a
  `hap-gateway` (a separate project, not part of OrbitMesh). Stateless: it keeps no pairing and no key, it only
  calls the gateway's HTTP API with an API key (settings `GatewayUrl` and `ApiKey`).
- Telemetry items `ThermostatInformations`, `SensorInformations` and `PlugInformations` (the last two with the same shape
  as the Zigbee2Mqtt and TPLinkSmartHome packages' items of the same name).
- Message handlers `SetTargetTemperature`, `SetThermostatMode`, `SetTemperatureRange`, `SetFanAuto`, `SetPower`,
  `SetBrightness` and `SetCharacteristic`.
