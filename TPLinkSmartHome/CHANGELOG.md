# Changelog - OrbitMesh.TPLinkSmartHome

Format: [Keep a Changelog](https://keepachangelog.com/). Version matches `<Version>` in
`OrbitMesh.TPLinkSmartHome.csproj`, which is what gets published (see the repo root
[README.md](../README.md#publishing)).

## [Unreleased]

## [1.1.6]

### Changed

- `OrbitMesh.Common` bumped to 1.3.0 - the package can now be started by an Edge that proves itself with a key pair
  (Server 1.6.0 and later): such an Edge gives it an access token in `ORBITMESH_PACKAGE_TOKENS` and an empty AccessKey,
  which Common 1.2.x ignores - the package then connected with no credential and the Server refused it (HTTP 403). Still
  works with an AccessKey, as before.

## [1.1.5]

### Changed

- `OrbitMesh.Common` bumped to 1.2.5 - fixes `PackageHost` crashing with a secondary
  `FormatException` whenever a message handler threw an exception whose message contained literal
  `{`/`}` (e.g. an ffmpeg error), which replaced the real error in the log with an unrelated stack
  trace.
- `Microsoft.AspNetCore.SignalR.Common` 10.0.13 added as a direct reference, pinning the version of
  the SignalR assembly the package pulls in transitively.
- `KasaTapoClient` bumped from 1.3.1 to 2.1.0 (major version).

## [1.1.4]

### Changed

- `OrbitMesh.Common` bumped to 1.2.2 - fixes a reconnect bug where `PackageHost` never sent the
  `IsReconnection` header, so the Server treated every reconnect (including an ordinary transient
  network blip) as brand new and purged this package's telemetry items, making values disappear for
  up to a full polling interval with nothing actually wrong.
- `KasaTapoClient` bumped to 1.3.1 - gates brightness control on the device's actual advertised
  capability instead of its device-type classification (split into `SupportsBrightnessControl`/
  `SupportsColorControl`/`SupportsColorTemperatureControl`), enabling it on more SMART-protocol
  devices (KS225, KS240, P135, S500D, S505D, S515D, HS220 rev. 3.26) that weren't previously
  recognized as dimmable.

## [1.1.3]

No functional change - version bump to exercise `publish-package.yml`.

## [1.1.2]

### Changed

- `KasaTapoClient` switched from a temporary local `ProjectReference` back to a normal NuGet
  `PackageReference` (`1.3.0`), now that a release with the dimmer-support fix
  (`SupportsLightControl` including `DeviceType.Dimmer`) has shipped and been verified to restore
  from nuget.org from a clean cache. No longer a blocker for CI publishing.

## [1.1.0]

### Fixed

- `PackageInfo.xml` was missing the placeholder `Version` attribute `Directory.Build.targets` needs
  to stamp the real `<Version>` into - `XmlPoke` can only overwrite an existing attribute, not
  create one, so it silently no-opped and the manifest kept reporting the hardcoded default
  (`"1.0.0"`) no matter what version was actually built/published.

## [1.0.0] - 2026-08-13

Baseline - v1.
