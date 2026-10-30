using OrbitMesh.Package;

namespace OrbitMesh.TomTomRouting;

/// <summary>Travel time for one route - same RealTime/Time shape the Waze package used, so consumers (the kiosk) read it unchanged.</summary>
[TelemetryItem]
public sealed class Route
{
    /// <summary>Estimated time in minutes with live traffic.</summary>
    public int RealTime { get; init; }

    /// <summary>Estimated time in minutes without any traffic delay.</summary>
    public int Time { get; init; }

    public int LengthInMeters { get; init; }
}

/// <summary>A named GPS point (Home, Daycare...) - see the "Places" setting.</summary>
public sealed class PlaceSetting
{
    public string Name { get; set; } = string.Empty;

    public double Latitude { get; set; }

    public double Longitude { get; set; }
}

/// <summary>A route between two named Places to poll periodically - see the "MonitoredRoutes" setting.</summary>
public sealed class MonitoredRouteSetting
{
    public string FromPlace { get; set; } = string.Empty;

    public string ToPlace { get; set; } = string.Empty;

    /// <summary>Days of the week the route is polled on (e.g. "Mon", "Tuesday"). Empty means every day.</summary>
    public List<string> Days { get; set; } = [];

    /// <summary>Local start of the polling window, "HH:mm". Empty (with End) means all day.</summary>
    public string? Start { get; set; }

    /// <summary>Local end (exclusive) of the polling window, "HH:mm".</summary>
    public string? End { get; set; }
}

internal sealed class CalculateRouteResponse
{
    public List<RouteDto> Routes { get; set; } = [];
}

internal sealed class RouteDto
{
    public SummaryDto Summary { get; set; } = new();
}

internal sealed class SummaryDto
{
    public int LengthInMeters { get; set; }

    /// <summary>Includes live traffic delay (TomTom documents this as true even with traffic=false).</summary>
    public int TravelTimeInSeconds { get; set; }

    public int NoTrafficTravelTimeInSeconds { get; set; }
}
