# Changelog - OrbitMesh.Waze

Format: [Keep a Changelog](https://keepachangelog.com/). Version matches `<Version>` in
`OrbitMesh.Waze.csproj`, which is what gets published (see the repo root
[README.md](../README.md#publishing)).

## [Unreleased]

## [1.1.7]

### Changed

- `OrbitMesh.Common` bumped to 1.3.0 - the package can now be started by an Edge that proves itself with a key pair
  (Server 1.6.0 and later): such an Edge gives it an access token in `ORBITMESH_PACKAGE_TOKENS` and an empty AccessKey,
  which Common 1.2.x ignores - the package then connected with no credential and the Server refused it (HTTP 403). Still
  works with an AccessKey, as before.

## [1.1.6]

### Fixed

- The sample `settings.json` shipped `RefreshIntervalSeconds` as a JSON number, which the local
  configuration loader rejects (it only accepts string values) - the package logged "Error while
  loading the local configuration file" at startup. Now `"300"`.

## [1.1.5]

### Fixed

- `MonitoredRoutes` and `RefreshIntervalSeconds` were read by the code but never declared in
  `PackageInfo.xml`, so a fresh install had no way to configure them and no `{FromPlace} to
  {ToPlace}` telemetry item was ever produced (the kiosk travel-time widget stayed empty).

## [1.1.4]

### Changed

- `OrbitMesh.Common` bumped to 1.2.5 - fixes `PackageHost` crashing with a secondary
  `FormatException` whenever a message handler threw an exception whose message contained literal
  `{`/`}` (e.g. an ffmpeg error), which replaced the real error in the log with an unrelated stack
  trace.
- `Microsoft.AspNetCore.SignalR.Common` 10.0.13 added as a direct reference, pinning the version of
  the SignalR assembly the package pulls in transitively.

## [1.1.3]

### Changed

- `OrbitMesh.Common` bumped to 1.2.2 - fixes a reconnect bug where `PackageHost` never sent the
  `IsReconnection` header, so the Server treated every reconnect (including an ordinary transient
  network blip) as brand new and purged this package's telemetry items, making values disappear for
  up to a full polling interval with nothing actually wrong.

## [1.1.2]

### Changed

- Updated example values in `PackageInfo.xml`.

## [1.1.1]

No functional change - version bump to exercise `publish-package.yml`.

## [1.1.0]

### Fixed

- `PackageInfo.xml` was missing the placeholder `Version` attribute `Directory.Build.targets` needs
  to stamp the real `<Version>` into - `XmlPoke` can only overwrite an existing attribute, not
  create one, so it silently no-opped and the manifest kept reporting the hardcoded default
  (`"1.0.0"`) no matter what version was actually built/published.

## [1.0.0] - 2026-08-13

Baseline - v1.
