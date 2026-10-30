using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace OrbitMesh.TomTomRouting;

/// <summary>
/// Client for TomTom's official Routing API (Calculate Route) - an API-key based service, unlike
/// the unofficial Waze endpoint this replaces. Coordinates are latitude,longitude. The key travels
/// in the query string as TomTom requires, so it must never end up in a log line: only the status
/// code is ever surfaced from a failed call, never the request URI.
/// </summary>
public sealed class TomTomClient(HttpClient httpClient)
{
    private const string BaseUrl = "https://api.tomtom.com/routing/1/calculateRoute";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<Route?> GetRouteAsync(string apiKey, double fromLatitude, double fromLongitude, double toLatitude, double toLongitude, CancellationToken cancellationToken = default)
    {
        var culture = CultureInfo.InvariantCulture;
        var locations = string.Create(culture, $"{fromLatitude:0.000000},{fromLongitude:0.000000}:{toLatitude:0.000000},{toLongitude:0.000000}");
        var url = $"{BaseUrl}/{locations}/json?key={Uri.EscapeDataString(apiKey)}&traffic=true&computeTravelTimeFor=all&routeType=fastest&travelMode=car";

        using var response = await httpClient.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Deliberately not response.EnsureSuccessStatusCode() + ex.Message: keeps the URL (and the key) out of the message.
            throw new HttpRequestException($"TomTom Routing API returned HTTP {(int)response.StatusCode} ({response.StatusCode}){StatusHint(response.StatusCode)}");
        }

        var body = await response.Content.ReadFromJsonAsync<CalculateRouteResponse>(JsonOptions, cancellationToken);
        return ToRoute(body);
    }

    internal static Route? ToRoute(CalculateRouteResponse? body)
    {
        var summary = body?.Routes.FirstOrDefault()?.Summary;
        if (summary == null)
        {
            return null;
        }
        return new Route
        {
            RealTime = ToMinutes(summary.TravelTimeInSeconds),
            Time = ToMinutes(summary.NoTrafficTravelTimeInSeconds > 0 ? summary.NoTrafficTravelTimeInSeconds : summary.TravelTimeInSeconds),
            LengthInMeters = summary.LengthInMeters
        };
    }

    private static int ToMinutes(int seconds) => (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);

    private static string StatusHint(System.Net.HttpStatusCode status) => status switch
    {
        System.Net.HttpStatusCode.Forbidden => " - check the ApiKey (inactive, or Routing API not enabled for it)",
        System.Net.HttpStatusCode.TooManyRequests => " - rate or quota exceeded, raise RefreshIntervalSeconds or narrow the polling windows",
        System.Net.HttpStatusCode.BadRequest => " - check the Places coordinates (must be near a road)",
        _ => string.Empty
    };
}
