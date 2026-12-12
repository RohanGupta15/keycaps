using System.IO;

namespace Keycaps;

/// <summary>User preferences, saved to settings.json next to the schedule. A missing or corrupt file means the defaults.</summary>
sealed class Settings
{
    public static readonly int[] WarnChoices = [0, 1, 5, 10, 15];

    /// <summary>Close button hides to the tray. When false it quits, unless a tool is busy (a pending shutdown keeps the PC awake).</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>Minutes before a shutdown to warn, with Snooze. 0 = no warning.</summary>
    public int WarnMinutes { get; set; } = 5;

    static string FilePath => Path.Combine(AppPaths.DataFolder, "settings.json");

    public static Settings Load() => Load(FilePath);

    public static Settings Load(string path)
    {
        var s = JsonFile.Load<Settings>(path);
        if (!WarnChoices.Contains(s.WarnMinutes))
            s.WarnMinutes = new Settings().WarnMinutes;
        return s;
    }

    public void Save() => Save(FilePath);

    public void Save(string path) => JsonFile.Save(path, this);
}
