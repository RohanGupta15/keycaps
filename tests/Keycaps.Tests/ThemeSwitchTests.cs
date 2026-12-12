namespace Keycaps.Tests;

public class SunTimesTests
{
    static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(3);

    static void Near(DateTime expectedUtc, DateTime? actual) =>
        Assert.InRange(actual!.Value, expectedUtc - Tolerance, expectedUtc + Tolerance);

    // Reference times from published sunrise tables (timeanddate.com), converted to UTC.
    [Fact]
    public void London_midsummer_and_midwinter()
    {
        var june = SunTimes.For(new DateOnly(2026, 6, 21), 51.51, -0.13);
        Near(new DateTime(2026, 6, 21, 3, 43, 0, DateTimeKind.Utc), june.Rise);
        Near(new DateTime(2026, 6, 21, 20, 21, 0, DateTimeKind.Utc), june.Set);

        var december = SunTimes.For(new DateOnly(2026, 12, 21), 51.51, -0.13);
        Near(new DateTime(2026, 12, 21, 8, 4, 0, DateTimeKind.Utc), december.Rise);
        Near(new DateTime(2026, 12, 21, 15, 54, 0, DateTimeKind.Utc), december.Set);
    }

    [Fact]
    public void New_Delhi_sunrise_falls_on_the_previous_UTC_day()
    {
        var june = SunTimes.For(new DateOnly(2026, 6, 21), 28.61, 77.21);
        Near(new DateTime(2026, 6, 20, 23, 54, 0, DateTimeKind.Utc), june.Rise);   // 05:24 IST
        Near(new DateTime(2026, 6, 21, 13, 52, 0, DateTimeKind.Utc), june.Set);    // 19:22 IST
    }

    [Fact]
    public void Arctic_has_polar_night_and_midnight_sun()
    {
        var winter = SunTimes.For(new DateOnly(2026, 12, 21), 69.65, 18.96);
        Assert.Null(winter.Rise);
        Assert.False(winter.PolarDay);

        var summer = SunTimes.For(new DateOnly(2026, 6, 21), 69.65, 18.96);
        Assert.Null(summer.Set);
        Assert.True(summer.PolarDay);
    }
}

public class ThemePlannerTests
{
    static readonly TimeZoneInfo India = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
    static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");

    static DateTime Utc(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    static ThemeSwitchSettings Custom(int lightHour, int darkHour) =>
        new() { Schedule = ThemeSchedule.CustomTimes, LightAt = TimeSpan.FromHours(lightHour), DarkAt = TimeSpan.FromHours(darkHour) };

    [Fact]
    public void Custom_times_before_light_is_still_last_nights_dark()
    {
        // 06:00 IST = 00:30 UTC: dark since 19:00 IST yesterday, light at 07:00 IST.
        var p = ThemePlanner.Current(Utc(12, 12, 0, 30), Custom(7, 19), India);
        Assert.True(p.Dark);
        Assert.Equal(Utc(12, 11, 13, 30), p.SinceUtc);
        Assert.Equal(Utc(12, 12, 1, 30), p.NextUtc);
    }

    [Fact]
    public void Custom_times_during_the_day_is_light()
    {
        var p = ThemePlanner.Current(Utc(12, 12, 6), Custom(7, 19), India);   // 11:30 IST
        Assert.False(p.Dark);
        Assert.Equal(Utc(12, 12, 1, 30), p.SinceUtc);
        Assert.Equal(Utc(12, 12, 13, 30), p.NextUtc);
    }

    [Fact]
    public void Custom_times_can_go_light_in_the_evening()
    {
        // Night-shift schedule: light at 20:00, dark at 08:00.
        var p = ThemePlanner.Current(Utc(12, 12, 18, 30), Custom(20, 8), India);   // 00:00 IST
        Assert.False(p.Dark);
        Assert.Equal(Utc(12, 12, 14, 30), p.SinceUtc);
    }

    [Fact]
    public void Same_period_gives_the_same_start_so_a_manual_switch_is_kept()
    {
        var a = ThemePlanner.Current(Utc(12, 12, 6), Custom(7, 19), India);
        var b = ThemePlanner.Current(Utc(12, 12, 9), Custom(7, 19), India);
        Assert.Equal(a.SinceUtc, b.SinceUtc);
    }

    [Fact]
    public void Sunset_with_offset()
    {
        var s = new ThemeSwitchSettings { SunsetOffset = 30 };
        var sunset = SunTimes.For(new DateOnly(2026, 12, 12), 28.61, 77.21).Set!.Value;

        Assert.False(ThemePlanner.Current(sunset.AddMinutes(29), s, India).Dark);
        var p = ThemePlanner.Current(sunset.AddMinutes(31), s, India);
        Assert.True(p.Dark);
        Assert.Equal(sunset.AddMinutes(30), p.SinceUtc);
    }

    [Fact]
    public void Custom_time_in_the_DST_gap_moves_an_hour_later()
    {
        // UK clocks skip 01:00-02:00 on 29 March 2026. Light at 01:30 then means 02:30 BST = 01:30 UTC.
        var s = new ThemeSwitchSettings { Schedule = ThemeSchedule.CustomTimes, LightAt = new TimeSpan(1, 30, 0), DarkAt = TimeSpan.FromHours(19) };
        var light = ThemePlanner.Transitions(new DateOnly(2026, 3, 29), s, London).First(t => !t.Dark).At;
        Assert.Equal(Utc(3, 29, 1, 30), light);
    }

    [Fact]
    public void Polar_night_start_does_not_move_at_midnight()
    {
        // Chokurdakh (70.6° N): no sunrise in mid-December. Local midnight is 13:00 UTC (UTC+11).
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Russia Time Zone 10");
        var s = new ThemeSwitchSettings();
        var before = ThemePlanner.Current(Utc(12, 15, 12, 50), s, zone);
        var after = ThemePlanner.Current(Utc(12, 15, 13, 10), s, zone);
        Assert.True(before.Dark);
        Assert.Equal(before.SinceUtc, after.SinceUtc);
        Assert.True(before.SinceUtc < Utc(12, 1, 0));   // began weeks ago, at the last sunset
    }

    [Fact]
    public void Every_Windows_time_zone_gives_a_period()
    {
        var s = new ThemeSwitchSettings();
        foreach (var zone in TimeZoneInfo.GetSystemTimeZones())
        {
            var p = ThemePlanner.Current(Utc(12, 12, 12), s, zone);
            Assert.True(p.SinceUtc <= Utc(12, 12, 12), zone.Id);
        }
    }

    [Fact]
    public void Named_time_zones_have_a_city()
    {
        var missing = TimeZoneInfo.GetSystemTimeZones()
            .Where(z => !z.Id.StartsWith("UTC") && z.Id != "Dateline Standard Time" && !TimeZoneLocations.Has(z.Id))
            .Select(z => z.Id);
        Assert.Empty(missing);
    }
}

public sealed class ThemeSwitchSettingsTests : IDisposable
{
    readonly string path = Path.Combine(Path.GetTempPath(), $"keycaps-theme-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(path);

    [Fact]
    public void Missing_file_gives_defaults_with_switching_off()
    {
        var s = ThemeSwitchSettings.Load(path);
        Assert.False(s.Enabled);
        Assert.Equal(ThemeSchedule.SunriseSunset, s.Schedule);
        Assert.Equal(ThemeTarget.Both, s.Target);
    }

    [Fact]
    public void Out_of_range_values_fall_back()
    {
        File.WriteAllText(path, """{"Schedule":9,"Target":-1,"SunsetOffset":7,"LightAt":"1.02:00:00"}""");
        var s = ThemeSwitchSettings.Load(path);
        Assert.Equal(ThemeSchedule.SunriseSunset, s.Schedule);
        Assert.Equal(ThemeTarget.Both, s.Target);
        Assert.Equal(0, s.SunsetOffset);
        Assert.Equal(TimeSpan.FromHours(7), s.LightAt);
    }

    [Fact]
    public void Round_trips()
    {
        var at = new DateTime(2026, 12, 12, 13, 30, 0, DateTimeKind.Utc);
        new ThemeSwitchSettings { Enabled = true, Schedule = ThemeSchedule.CustomTimes, SunriseOffset = -15, AppliedPeriod = at }.Save(path);
        var s = ThemeSwitchSettings.Load(path);
        Assert.True(s.Enabled);
        Assert.Equal(ThemeSchedule.CustomTimes, s.Schedule);
        Assert.Equal(-15, s.SunriseOffset);
        Assert.Equal(at, s.AppliedPeriod);
    }
}
