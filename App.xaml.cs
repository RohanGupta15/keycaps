using System.Threading;
using System.Windows;

namespace Keycaps;

public partial class App : Application
{
    Mutex? instance;
    EventWaitHandle? showRequest;

    protected override void OnStartup(StartupEventArgs e)
    {
        // --dry-run: tools log what they would do instead of doing it, and use their own data folder.
        AppPaths.DryRun = e.Args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));

        // One instance only: it may be keeping the PC awake from the tray. A second launch just shows it.
        var name = AppPaths.DryRun ? "Keycaps.DryRun" : "Keycaps";
        instance = new Mutex(true, $@"Local\{name}", out var first);
        showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Show");
        if (!first)
        {
            showRequest.Set();
            Shutdown();
            return;
        }

        if (!AppPaths.DryRun)
        {
            // The standalone Shutdown Timer (v1, v2) would schedule the same shutdowns as Keycaps.
            if (Mutex.TryOpenExisting(@"Local\Keycaps.ShutdownTimer", out var old))
            {
                old.Dispose();
                MessageBox.Show("Shutdown Timer is still running. Exit it from its tray icon, then start Keycaps again.\n\n" +
                                "Keycaps includes Shutdown Timer and keeps your schedule and settings.",
                    "Keycaps", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            Migration.Run();
        }

        base.OnStartup(e);
        AutoStart.FixPath();
        var window = new ShellWindow();
        MainWindow = window;
        // Started with Windows: stay in the tray. A manual launch always opens the window.
        if (!e.Args.Any(a => string.Equals(a, AutoStart.BackgroundArg, StringComparison.OrdinalIgnoreCase)))
            window.Show();

        ThreadPool.RegisterWaitForSingleObject(showRequest,
            (_, _) => Dispatcher.BeginInvoke(() => window.ShowTool(null)), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        showRequest?.Dispose();
        base.OnExit(e);
    }
}
