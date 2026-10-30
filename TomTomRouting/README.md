# OrbitMesh.TomTomRouting

Travel times with live traffic between named places, via [TomTom's Routing API](https://developer.tomtom.com/routing-api/documentation/routing/calculate-route).
An API-key based replacement for the [Waze](../Waze/README.md) package.

- NuGet: `OrbitMesh.TomTomRouting`
- Depends on `OrbitMesh.Common` (see the main `orbitmesh` repo).
- Needs a TomTom API key (free account at <https://developer.tomtom.com>) with the Routing API enabled.
  Check the current free quota on TomTom's [pricing page](https://docs.tomtom.com/pricing) - it is the
  reason `MonitoredRoutes` supports polling windows.

## Settings

| Name | Type | Required | Description |
|---|---|---|---|
| `ApiKey` | Password | yes | TomTom API key. |
| `Places` | JsonObject | yes | Named GPS points (`{Name, Latitude, Longitude}`). |
| `MonitoredRoutes` | JsonObject | no | Routes (`{FromPlace, ToPlace, Days, Start, End}`) between two `Places`, polled periodically. Each is pushed as a telemetry item named `{FromPlace} to {ToPlace}` (e.g. `Home to Daycare`, which is what the kiosk reads) with `RealTime` and `Time` in minutes. |
| `RefreshIntervalSeconds` | Int32 | no | Seconds between two refreshes (default 300, minimum 30). |

`Days` (`"Mon"`..`"Sun"` or full English names, empty = every day) and `Start`/`End` (`"HH:mm"`, server
local time, `End` exclusive, may cross midnight) are optional and limit when a route is polled. Outside
its window a route is not queried and its telemetry item simply expires.

Example, matching the kiosk's commute windows (7-9h to the daycare, 16-18h back):

```json
[
  { "FromPlace": "Home",    "ToPlace": "Daycare", "Days": ["Mon","Tue","Wed","Thu","Fri"], "Start": "07:00", "End": "09:00" },
  { "FromPlace": "Daycare", "ToPlace": "Home",    "Days": ["Mon","Tue","Wed","Thu","Fri"], "Start": "16:00", "End": "18:00" }
]
```

That is about 48 calls a day on commute days (two 2h windows at 5 min), around 1,000 a month.

## Message handlers

- `GetTravelTime(fromPlace, toPlace)` - current travel time between two configured places, ignoring windows.
- `GetPlaceNames()` - the configured place names.

See [CHANGELOG.md](CHANGELOG.md) for version history, and the repo root
[README.md](../README.md) for how to build and publish this package.
