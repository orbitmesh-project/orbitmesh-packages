# Changelog - OrbitMesh.Ntfy

Format: [Keep a Changelog](https://keepachangelog.com/). Version matches `<Version>` in
`OrbitMesh.Ntfy.csproj`, which is what gets published (see the repo root
[README.md](../README.md#publishing)).

## [Unreleased]

## [1.0.3]

### Changed

- `OrbitMesh.Common` bumped to 1.3.0 - the package can now be started by an Edge that proves itself with a key pair
  (Server 1.6.0 and later): such an Edge gives it an access token in `ORBITMESH_PACKAGE_TOKENS` and an empty AccessKey,
  which Common 1.2.x ignores - the package then connected with no credential and the Server refused it (HTTP 403). Still
  works with an AccessKey, as before.

## [1.0.2]

### Changed

- `OrbitMesh.Common` bumped to 1.2.5 - fixes `PackageHost` crashing with a secondary
  `FormatException` whenever a message handler threw an exception whose message contained literal
  `{`/`}` (e.g. an ffmpeg error), which replaced the real error in the log with an unrelated stack
  trace.
- `Microsoft.AspNetCore.SignalR.Common` 10.0.13 added as a direct reference, pinning the version of
  the SignalR assembly the package pulls in transitively.

## [1.0.1]

### Fixed

- `Notify` with `priority`/`tags` set always failed with a 400 from ntfy ("request body must be
  valid JSON" - a misleading message for what's actually a schema validation failure) - confirmed
  empirically against a real ntfy.sh request that the JSON publish endpoint requires `priority` as a
  number (1-5) and `tags` as a JSON array, unlike the header-based publish variant (which accepts a
  priority name like `"high"` and a comma-separated tags string - what this package was sending
  as-is). `Notify`'s own parameters are unchanged (still friendly strings, e.g. `priority: "high"`,
  `tags: "warning,skull"`) - the conversion now happens internally before the JSON request is built.

## [1.0.0]

Baseline - v1.

### Added

- `Notify` Shared message handler - any other package can call it directly without namespacing under
  `Ntfy/`, to send a push notification via ntfy (public instance or self-hosted) without needing its
  own ntfy integration.
