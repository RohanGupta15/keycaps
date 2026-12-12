using Microsoft.Win32;

namespace Keycaps.Tests;

public sealed class MigrationTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), $"keycaps-migration-{Guid.NewGuid():N}");
    readonly string keyPath = $@"Software\Keycaps.Tests\{Guid.NewGuid():N}";
    readonly RegistryKey run, approved;

    string Old => Path.Combine(root, "ShutdownTimer");
    string New => Path.Combine(root, "Keycaps");

    public MigrationTests()
    {
        run = Registry.CurrentUser.CreateSubKey(keyPath + @"\Run");
        approved = Registry.CurrentUser.CreateSubKey(keyPath + @"\Approved");
    }

    public void Dispose()
    {
        run.Dispose();
        approved.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Copies_old_data_once_and_keeps_the_old_folder()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(Old, "scheduled.txt"), "x");

        Migration.CopyData(Old, New);
        Assert.Equal("x", File.ReadAllText(Path.Combine(New, "scheduled.txt")));
        Assert.True(File.Exists(Path.Combine(New, "settings.json")));
        Assert.True(File.Exists(Path.Combine(Old, "scheduled.txt")));
        Assert.False(Directory.Exists(New + ".migrating"));

        // Once Keycaps has its own folder, the old one is never copied over it again.
        File.WriteAllText(Path.Combine(Old, "scheduled.txt"), "stale");
        Migration.CopyData(Old, New);
        Assert.Equal("x", File.ReadAllText(Path.Combine(New, "scheduled.txt")));
    }

    [Fact]
    public void No_old_folder_does_nothing()
    {
        Migration.CopyData(Old, New);
        Assert.False(Directory.Exists(New));
    }

    [Fact]
    public void Leftover_half_copy_is_replaced()
    {
        Directory.CreateDirectory(Old);
        File.WriteAllText(Path.Combine(Old, "settings.json"), "{}");
        Directory.CreateDirectory(New + ".migrating");
        File.WriteAllText(Path.Combine(New + ".migrating", "junk"), "");

        Migration.CopyData(Old, New);
        Assert.True(File.Exists(Path.Combine(New, "settings.json")));
        Assert.False(File.Exists(Path.Combine(New, "junk")));
    }

    [Fact]
    public void Moves_the_run_entry_and_keeps_task_manager_off()
    {
        run.SetValue("ShutdownTimer", @"""C:\old\ShutdownTimer.exe"" --background");
        byte[] off = [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        approved.SetValue("ShutdownTimer", off, RegistryValueKind.Binary);

        Migration.MoveRunEntry(run, approved, "ShutdownTimer", "Keycaps", @"""C:\new\Keycaps.exe"" --background");

        Assert.Null(run.GetValue("ShutdownTimer"));
        Assert.Null(approved.GetValue("ShutdownTimer"));
        Assert.Equal(@"""C:\new\Keycaps.exe"" --background", run.GetValue("Keycaps"));
        Assert.Equal(off, approved.GetValue("Keycaps"));
    }

    [Fact]
    public void Existing_new_entry_wins()
    {
        run.SetValue("ShutdownTimer", "old");
        run.SetValue("Keycaps", "mine");

        Migration.MoveRunEntry(run, approved, "ShutdownTimer", "Keycaps", "new");

        Assert.Null(run.GetValue("ShutdownTimer"));
        Assert.Equal("mine", run.GetValue("Keycaps"));
    }

    [Fact]
    public void No_old_entry_registers_nothing()
    {
        Migration.MoveRunEntry(run, null, "ShutdownTimer", "Keycaps", "new");
        Assert.Null(run.GetValue("Keycaps"));
    }
}
