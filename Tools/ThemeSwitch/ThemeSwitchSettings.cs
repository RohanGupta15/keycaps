using System.IO;

namespace Keycaps;

enum ThemeSchedule { SunriseSunset, CustomTimes }

/// <summary>What to switch: app windows, Windows itself (taskbar, Start), or both.</summary>
enum ThemeTarget { Both, Apps, System }

/// <summary>Theme Switch's settings and state, saved to themeswitch.json. A missing or corrupt file means the defaults.</summary>
sealed class ThemeSwitchSettings
{
    public static readonly int[] OffsetChoices = [-60, -30, -15, 0, 15, 30, 60];

    public bool Enabled { get; set; }
    public ThemeSchedule Schedule { get; set; } = ThemeSchedule.SunriseSunset;
    public ThemeTarget Target { get; set; } = ThemeTarget.Both;

    /// <summary>Minutes after sunrise to go light, and after sunset to go dark. Negative is before.</summary>
    public int SunriseOffset { get; set; }
    public int SunsetOffset { get; set; }

    public TimeSpan LightAt { get; set; } = new(7, 0, 0);
    public TimeSpan DarkAt { get; set; } = new(19, 0, 0);

    /// <summary>
    /// Start (UTC) of the scheduled period whose theme was last applied. A new period applies its theme once;
    /// if the user switches by hand in the middle of one, that choice stays until the next.
    /// </summary>
    public DateTime? AppliedPeriod { get; set; }

    static string FilePath => Path.Combine(AppPaths.DataFolder, "themeswitch.json");

    public static ThemeSwitchSettings Load() => Load(FilePath);

    public static ThemeSwitchSettings Load(string path)
    {
        var s = JsonFile.Load<ThemeSwitchSettings>(path);
        var d = new ThemeSwitchSettings();
        if (!Enum.IsDefined(s.Schedule)) s.Schedule = d.Schedule;
        if (!Enum.IsDefined(s.Target)) s.Target = d.Target;
        if (!OffsetChoices.Contains(s.SunriseOffset)) s.SunriseOffset = 0;
        if (!OffsetChoices.Contains(s.SunsetOffset)) s.SunsetOffset = 0;
        if (s.LightAt < TimeSpan.Zero || s.LightAt >= TimeSpan.FromDays(1)) s.LightAt = d.LightAt;
        if (s.DarkAt < TimeSpan.Zero || s.DarkAt >= TimeSpan.FromDays(1)) s.DarkAt = d.DarkAt;
        return s;
    }

    public void Save() => Save(FilePath);

    public void Save(string path) => JsonFile.Save(path, this);
}
