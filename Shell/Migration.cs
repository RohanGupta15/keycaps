using System.IO;
using Microsoft.Win32;

namespace Keycaps;

/// <summary>
/// Carries a Shutdown Timer (v1, v2) install over to Keycaps on first run: its settings and pending
/// schedule, and its Start with Windows entry, so it doesn't start alongside Keycaps and schedule twice.
/// The old data folder is copied, not moved, so the old exe still works if the user goes back to it.
/// </summary>
static class Migration
{
    public const string OldRunValue = "ShutdownTimer";

    public static void Run()
    {
        try { CopyData(AppPaths.OldDataFolder, AppPaths.DataFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // starts with defaults instead

        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(AutoStart.RunKey, writable: true);
            using var approved = Registry.CurrentUser.OpenSubKey(AutoStart.ApprovedKey, writable: true);
            if (run is not null)
                MoveRunEntry(run, approved, OldRunValue, AutoStart.ValueName, AutoStart.Command);
        }
        catch (Exception e) when (AutoStart.IsRegistryFailure(e)) { } // best effort: the tray menu still shows the real state
    }

    /// <summary>Copies the top-level files of <paramref name="from"/> into a new <paramref name="to"/>. Does nothing once <paramref name="to"/> exists.</summary>
    public static void CopyData(string from, string to)
    {
        if (Directory.Exists(to) || !Directory.Exists(from))
            return;
        // Copy into a temporary folder and rename it at the end, so a half-done copy is never taken as done.
        var temp = to + ".migrating";
        if (Directory.Exists(temp))
            Directory.Delete(temp, recursive: true);
        Directory.CreateDirectory(temp);
        foreach (var file in Directory.GetFiles(from))
            File.Copy(file, Path.Combine(temp, Path.GetFileName(file)));
        Directory.Move(temp, to);
    }

    /// <summary>
    /// Replaces the old Run value with the new one, keeping a Task Manager "disabled" state.
    /// If the new value already exists it wins, and the old one is only removed.
    /// </summary>
    public static void MoveRunEntry(RegistryKey run, RegistryKey? approved, string oldName, string newName, string command)
    {
        if (run.GetValue(oldName) is not string)
            return;
        if (run.GetValue(newName) is null)
        {
            run.SetValue(newName, command);
            if (approved?.GetValue(oldName) is byte[] state)
                approved.SetValue(newName, state, RegistryValueKind.Binary);
        }
        run.DeleteValue(oldName, throwOnMissingValue: false);
        approved?.DeleteValue(oldName, throwOnMissingValue: false);
    }
}
