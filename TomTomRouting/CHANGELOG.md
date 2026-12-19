# Changelog - OrbitMesh.TomTomRouting

Format: [Keep a Changelog](https://keepachangelog.com/). Version matches `<Version>` in
`OrbitMesh.TomTomRouting.csproj`, which is what gets published (see the repo root
[README.md](../README.md#publishing)).

## [Unreleased]

## [1.0.2]

### Changed

- `OrbitMesh.Common` bumped to 1.3.0 - the package can now be started by an Edge that proves itself with a key pair
  (Server 1.6.0 and later): such an Edge gives it an access token in `ORBITMESH_PACKAGE_TOKENS` and an empty AccessKey,
  which Common 1.2.x ignores - the package then connected with no credential and the Server refused it (HTTP 403). Still
  works with an AccessKey, as before.

## [1.0.1]

### Fixed

- `Time` (minutes without traffic) was always equal to `RealTime`: TomTom only returns
  `noTrafficTravelTimeInSeconds` when `computeTravelTimeFor=all` is requested, and the request did not
  ask for it, so the fallback to the live-traffic time kicked in every time. Now requested - the
  difference between `RealTime` and `Time` is the current traffic delay.

## [1.0.0]

### Added

- First release. Travel times with live traffic between named places via TomTom's official Routing
  API (Calculate Route), replacing the [Waze](../Waze/README.md) package whose unofficial endpoint
  started answering HTTP 403 to non-browser TLS clients in late September 2026.
- `MonitoredRoutes` entries are pushed as telemetry items named `{FromPlace} to {ToPlace}` with the
  same `RealTime`/`Time` minutes the Waze package produced, so the kiosk reads them unchanged.
- Optional per-route polling window (`Days`, `Start`, `End`, server local time) to stay inside
  TomTom's free quota: a commute route only needs polling during the commute.
- Message handlers `GetTravelTime(fromPlace, toPlace)` and `GetPlaceNames()`.
- Package icon (`route-icon.png`): an original route glyph, deliberately not TomTom's logo - TomTom's
  trademark guidelines reserve its marks for TomTom.
