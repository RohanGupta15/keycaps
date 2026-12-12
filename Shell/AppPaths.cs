using System.IO;

namespace Keycaps;

static class AppPaths
{
    /// <summary>--dry-run: tools log what they would do instead of doing it, and keep their data in a separate folder.</summary>
    public static bool DryRun { get; set; }

    public static string DataFolder => Path.Combine(LocalAppData, DryRun ? "Keycaps-dryrun" : "Keycaps");

    /// <summary>Where Shutdown Timer kept its data before it became part of Keycaps (v1 and v2).</summary>
    public static string OldDataFolder => Path.Combine(LocalAppData, "ShutdownTimer");

    static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
}
