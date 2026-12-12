namespace Keycaps;

/// <summary>The scheduled theme now: dark or light, since when, and when it next changes (null if not within days, near the poles).</summary>
readonly record struct ThemePeriod(bool Dark, DateTime SinceUtc, DateTime? NextUtc);

/// <summary>
/// Works out which theme the schedule wants at a given moment. Pure, so it is unit-tested; ThemeSwitchPage
/// asks it on every check rather than setting timers, so sleep, restarts and DST changes need no special cases.
/// </summary>
static class ThemePlanner
{
    public static ThemePeriod Current(DateTime nowUtc, ThemeSwitchSettings s, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone));
        var all = Enumerable.Range(-3, 6)
            .SelectMany(i => Transitions(today.AddDays(i), s, zone))
            .OrderBy(t => t.At)
            .ToList();

        var last = all.FindLastIndex(t => t.At <= nowUtc);   // always found: every day has at least one
        var dark = all[last].Dark;
        // The period began at the first of a run of same-theme transitions (polar days repeat one per day).
        var first = last;
        while (first > 0 && all[first - 1].Dark == dark)
            first--;
        var since = first > 0 ? all[first].At : RunStart(today.AddDays(-4), all[0].At, dark, s, zone);
        var next = all.Skip(last + 1).FirstOrDefault(t => t.Dark != dark);
        return new ThemePeriod(dark, since, next == default ? null : next.At);
    }

    /// <summary>
    /// The run of same-theme days reaches back past the window (polar night or midnight sun): find where it began,
    /// so the start doesn't slide every midnight and re-apply the theme over a manual switch.
    /// </summary>
    static DateTime RunStart(DateOnly day, DateTime start, bool dark, ThemeSwitchSettings s, TimeZoneInfo zone)
    {
        for (var i = 0; i < 200; i++, day = day.AddDays(-1))   // polar night lasts at most about six months
        {
            foreach (var t in Transitions(day, s, zone).OrderByDescending(t => t.At))
            {
                if (t.Dark != dark) return start;
                start = t.At;
            }
        }
        return DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);   // never changes (at a pole): a fixed start
    }

    /// <summary>The day's switches in UTC: to light, then to dark (or one at midnight when the sun stays up or down).</summary>
    public static IEnumerable<(DateTime At, bool Dark)> Transitions(DateOnly day, ThemeSwitchSettings s, TimeZoneInfo zone)
    {
        if (s.Schedule == ThemeSchedule.CustomTimes)
        {
            yield return (ToUtc(day, s.LightAt, zone), false);
            yield return (ToUtc(day, s.DarkAt, zone), true);
            yield break;
        }

        var place = TimeZoneLocations.For(zone);
        var sun = SunTimes.For(day, place.Latitude, place.Longitude);
        if (sun is { Rise: { } rise, Set: { } set })
        {
            yield return (rise.AddMinutes(s.SunriseOffset), false);
            yield return (set.AddMinutes(s.SunsetOffset), true);
        }
        else
        {
            yield return (ToUtc(day, TimeSpan.Zero, zone), !sun.PolarDay);
        }
    }

    static DateTime ToUtc(DateOnly day, TimeSpan time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.FromTimeSpan(time));
        if (zone.IsInvalidTime(local))   // skipped by a DST change: use the same clock time an hour later
            local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>Sunrise and sunset today, in the zone's local time, for the page to show.</summary>
    public static SunDay SunToday(DateTime nowUtc, TimeZoneInfo zone)
    {
        var place = TimeZoneLocations.For(zone);
        var sun = SunTimes.For(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone)), place.Latitude, place.Longitude);
        return sun with
        {
            Rise = sun.Rise is { } r ? TimeZoneInfo.ConvertTimeFromUtc(r, zone) : null,
            Set = sun.Set is { } t ? TimeZoneInfo.ConvertTimeFromUtc(t, zone) : null,
        };
    }
}
