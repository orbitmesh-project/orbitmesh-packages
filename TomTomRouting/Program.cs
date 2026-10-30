using OrbitMesh.Package;

namespace OrbitMesh.TomTomRouting;

/// <summary>
/// Travel times between named places via TomTom's official Routing API (Calculate Route, live
/// traffic). Replaces the Waze package, whose unofficial endpoint started rejecting non-browser
/// TLS clients with HTTP 403 in late September 2026. Each MonitoredRoutes entry is pushed as a
/// telemetry item named "{FromPlace} to {ToPlace}" with the same RealTime/Time minutes the Waze
/// package produced, so the kiosk reads it unchanged.
/// </summary>
public sealed class TomTomRoutingPackage : IPackage
{
    private static readonly HttpClient HttpClient = new();
    private readonly TomTomClient _client = new(HttpClient);
    private CancellationTokenSource? _cts;

    public static void Main(string[] args) => PackageHost.Start<TomTomRoutingPackage>(args);

    public void OnStart()
    {
        PackageHost.WriteInfo("Package starting - IsRunning: {0} - IsConnected: {1}", PackageHost.IsRunning, PackageHost.IsConnected);
        _cts = new CancellationTokenSource();
        _ = RunPollingLoopAsync(_cts.Token);
    }

    public void OnPreShutdown() => _cts?.Cancel();

    public void OnShutdown() => _cts?.Dispose();

    // Polled on a fixed interval: live traffic doesn't change every few seconds, and each poll is a
    // billable call against the API key's quota. Routes outside their polling window are skipped
    // entirely - their telemetry item simply expires (lifetime = 2 intervals), which is what the
    // kiosk expects ("discreet by default" outside commute hours).
    private async Task RunPollingLoopAsync(CancellationToken cancellationToken)
    {
        while (PackageHost.IsRunning && !cancellationToken.IsCancellationRequested)
        {
            PackageHost.TryGetSettingValue<int>("RefreshIntervalSeconds", out var refreshIntervalSeconds, 300);
            var interval = Math.Max(refreshIntervalSeconds, 30);
            var now = DateTime.Now;
            foreach (var monitored in GetMonitoredRoutes().Where(r => PollingWindow.IsActive(r, now)))
            {
                try
                {
                    var route = await FetchRouteAsync(monitored.FromPlace, monitored.ToPlace, cancellationToken);
                    if (route != null)
                    {
                        PackageHost.PushTelemetryItem($"{monitored.FromPlace} to {monitored.ToPlace}", route, lifetime: Math.Max(interval * 2, 60));
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    PackageHost.WriteError("Unable to refresh route '{0} -> {1}' : {2}", monitored.FromPlace, monitored.ToPlace, ex.Message);
                }
            }
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    [MessageHandler(Description = "Gets the current travel time (live traffic) between two named places configured in the \"Places\" setting, regardless of the polling windows.")]
    public async Task<Route?> GetTravelTime(string fromPlace, string toPlace) => await FetchRouteAsync(fromPlace, toPlace, CancellationToken.None);

    [MessageHandler(Description = "Lists the place names configured in the \"Places\" setting.")]
    public List<string> GetPlaceNames() => GetPlaces().Select(p => p.Name).ToList();

    private async Task<Route?> FetchRouteAsync(string fromPlace, string toPlace, CancellationToken cancellationToken)
    {
        var apiKey = PackageHost.GetSettingValue<string>("ApiKey");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            PackageHost.WriteWarn("No \"ApiKey\" setting configured - get a free TomTom key at https://developer.tomtom.com");
            return null;
        }

        var places = GetPlaces();
        var from = places.FirstOrDefault(p => p.Name.Equals(fromPlace, StringComparison.OrdinalIgnoreCase));
        var to = places.FirstOrDefault(p => p.Name.Equals(toPlace, StringComparison.OrdinalIgnoreCase));
        if (from == null || to == null)
        {
            PackageHost.WriteWarn("Unknown place(s) '{0}' -> '{1}': check the \"Places\" setting", fromPlace, toPlace);
            return null;
        }

        var route = await _client.GetRouteAsync(apiKey, from.Latitude, from.Longitude, to.Latitude, to.Longitude, cancellationToken);
        if (route == null)
        {
            PackageHost.WriteWarn("TomTom returned no route for '{0}' -> '{1}'", fromPlace, toPlace);
            return null;
        }
        PackageHost.WriteInfo("{0} -> {1} : {2} min (real-time), {3} min (no traffic)", fromPlace, toPlace, route.RealTime, route.Time);
        return route;
    }

    private static List<PlaceSetting> GetPlaces() => PackageHost.GetSettingAsJson<List<PlaceSetting>>("Places") ?? [];

    private static List<MonitoredRouteSetting> GetMonitoredRoutes() => PackageHost.GetSettingAsJson<List<MonitoredRouteSetting>>("MonitoredRoutes") ?? [];
}
