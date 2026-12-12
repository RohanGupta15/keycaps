using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Keycaps;

/// <summary>Runs shutdown.exe, or with --dry-run only logs what it would run.</summary>
static class ShutdownCommand
{
    /// <summary>Starts Windows' shutdown countdown. /d p:0:0 logs it as a planned shutdown.</summary>
    public static (int code, string output) Schedule(TimeSpan delay, DateTime target)
    {
        var seconds = Math.Clamp((long)Math.Ceiling(delay.TotalSeconds), 1, 315_360_000);
        var label = target.ToString("h:mm tt", CultureInfo.InvariantCulture);
        return Run($"/s /t {seconds} /d p:0:0 /c \"Scheduled shutdown at {label} (Shutdown Timer).\"");
    }

    /// <summary>Cancels a pending shutdown. Fails harmlessly (exit 1116) when none is pending.</summary>
    public static void Abort() => Run("/a");

    static (int code, string output) Run(string args)
    {
        if (AppPaths.DryRun)
        {
            Directory.CreateDirectory(AppPaths.DataFolder);
            File.AppendAllText(Path.Combine(AppPaths.DataFolder, "dry-run.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  shutdown {args}{Environment.NewLine}");
            return (0, "");
        }

        var psi = new ProcessStartInfo("shutdown.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output.Trim());
    }
}
