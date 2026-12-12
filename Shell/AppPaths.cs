using System.IO;

namespace Keycaps;

static class AppPaths
{
    /// <summary>--dry-run: tools log what they would do instead of doing it, and keep their data in a separate folder.</summary>
    public static bool DryRun { get; set; }

    public static string DataFolder => Path.Combine(LocalAppData, DryRun ? "Keycaps-dryrun" : "Keycaps");

    /// <summary>Where Shutdown Timer kept its data before it became part of Keycaps (v1 and v2).</summary>
    public static string OldDataFolder => Path.Combine(LocalAppData, "ShutdownTimer");

    /// <summary>In --dry-run, tools write what they would have done here instead of doing it.</summary>
    public static void LogDryRun(string what)
    {
        Directory.CreateDirectory(DataFolder);
        File.AppendAllText(Path.Combine(DataFolder, "dry-run.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {what}{Environment.NewLine}");
    }

    static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
}
