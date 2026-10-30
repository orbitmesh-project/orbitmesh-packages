using System.Globalization;

namespace OrbitMesh.TomTomRouting;

/// <summary>
/// Decides whether a monitored route is due for polling at a given local time. Windows exist to
/// keep API usage inside the free tier: a commute route only needs polling during the commute,
/// not around the clock.
/// </summary>
public static class PollingWindow
{
    public static bool IsActive(MonitoredRouteSetting route, DateTime localNow)
    {
        if (route.Days.Count > 0 && !route.Days.Any(d => DayMatches(d, localNow.DayOfWeek)))
        {
            return false;
        }

        var hasStart = TryParseTime(route.Start, out var start);
        var hasEnd = TryParseTime(route.End, out var end);
        if (!hasStart && !hasEnd)
        {
            return true;
        }

        // A half-specified window is a config mistake; treat the missing bound as the day's edge
        // rather than silently polling all day or never.
        var time = TimeOnly.FromDateTime(localNow);
        var from = hasStart ? start : TimeOnly.MinValue;
        var to = hasEnd ? end : TimeOnly.MaxValue;
        return from <= to
            ? time >= from && time < to
            : time >= from || time < to; // window crossing midnight, e.g. 22:00-02:00
    }

    private static bool DayMatches(string configured, DayOfWeek day)
    {
        var value = configured.Trim();
        if (Enum.TryParse<DayOfWeek>(value, ignoreCase: true, out var parsed))
        {
            return parsed == day;
        }
        // "Mon", "tue", ... - first three letters of the English day name.
        return value.Length == 3 && day.ToString().StartsWith(value, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseTime(string? value, out TimeOnly time)
    {
        time = default;
        return !string.IsNullOrWhiteSpace(value)
            && TimeOnly.TryParseExact(value.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }
}
