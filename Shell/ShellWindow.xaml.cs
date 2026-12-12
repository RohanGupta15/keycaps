using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Keycaps;

/// <summary>
/// The Keycaps window: a menu with one page per tool, plus Settings. Closing or minimizing it hides it to
/// the tray, where the tools keep running.
/// </summary>
public partial class ShellWindow : Window
{
    internal Settings Settings { get; } = Settings.Load();

    readonly List<ITool> tools = [];
    readonly Dictionary<ITool, RadioButton> navItems = [];
    readonly TrayIcon tray;
    bool exiting;

    public ShellWindow()
    {
        InitializeComponent();
        tray = new TrayIcon(() => ShowTool(null), OpenSettings, ExitApp);

        AddTool(new ShutdownTimerPage(this));
        AddTool(new ThemeSwitchPage(this));

        CloseCombo.SelectedIndex = Settings.CloseToTray ? 0 : 1;
        VersionText.Text = $"Version {typeof(ShellWindow).Assembly.GetName().Version?.ToString(3)}";
        navItems[tools[0]].IsChecked = true;
        RefreshTray();
    }

    void AddTool(ITool tool)
    {
        tools.Add(tool);

        var item = new RadioButton
        {
            Style = (Style)FindResource("NavItem"),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { tool.Icon, new TextBlock { Text = tool.Title, Margin = new Thickness(12, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(item, tool.Title);
        item.Checked += (_, _) => ShowPage(tool.Page);
        navItems[tool] = item;
        ToolNav.Children.Add(item);

        if (tool.SettingsSection is { } section)
        {
            ToolSettings.Children.Add(new TextBlock
            {
                Text = tool.Title,
                Style = (Style)FindResource("SectionLabel"),
                Margin = new Thickness(4, 16, 0, 8),
            });
            ToolSettings.Children.Add(section);
        }

        tray.AddToolItems(tool.TrayItems);
    }

    void ShowPage(FrameworkElement? page)
    {
        PageHost.Content = page;
        SettingsPanel.Visibility = page is null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Opens the window on <paramref name="tool"/>'s page (null: whatever page was open). <paramref name="toFront"/> puts it in front of other apps.</summary>
    internal void ShowTool(ITool? tool, bool toFront = false)
    {
        // A tool can ask while it's still being constructed (a missed shutdown at startup): the constructor selects the first page then.
        if (tool is not null && navItems.TryGetValue(tool, out var item))
            item.IsChecked = true;
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        if (toFront)
        {
            Topmost = true;    // in front of whatever the user is doing, without staying on top
            Topmost = false;
        }
    }

    public void Notify(string title, string text) => tray.Notify(title, text);

    /// <summary>Tools call this when their status changes.</summary>
    public void RefreshTray()
    {
        var exitNotes = tools.Select(t => t.ExitNote).OfType<string>().ToList();
        tray.Update(string.Join(" · ", tools.Select(t => t.TrayStatus)), exitNotes.Count > 0 ? string.Join(", ", exitNotes) : null);
    }

    // ---------- Mica window chrome ----------

    [StructLayout(LayoutKind.Sequential)]
    struct Margins { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    const int GWL_STYLE = -16;
    const int WS_SYSMENU = 0x00080000;
    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWA_CAPTION_COLOR = 35;
    const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    const int DWMSBT_TABBEDWINDOW = 4; // Mica Alt
    const int DWMWCP_ROUND = 2;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = Colors.Transparent;

        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);

        int round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        ApplyDarkMode(hwnd);

        // With the frame extended, DWM still paints its caption band (in the accent colour when
        // "Show accent colour on title bars" is on) and its own caption buttons over ours.
        // COLOR_NONE stops the band; dropping WS_SYSMENU stops the buttons. Alt+F4 still works.
        int captionNone = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionNone, sizeof(int));
        SetWindowLong(hwnd, GWL_STYLE, GetWindowLong(hwnd, GWL_STYLE) & ~WS_SYSMENU);

        int backdrop = DWMSBT_TABBEDWINDOW;
        if (DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int)) != 0)
            SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush"); // pre-22H2: solid fallback

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Closed += (_, _) => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
            Dispatcher.Invoke(() => ApplyDarkMode(new WindowInteropHelper(this).Handle));
    }

    // Mica's tint follows this flag, so keep it in sync with the Windows app theme.
    static void ApplyDarkMode(IntPtr hwnd)
    {
        var light = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is int v && v != 0;
        int dark = light ? 0 : 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    void Close_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    // ---------- Settings ----------

    void SettingsNav_Checked(object sender, RoutedEventArgs e)
    {
        SyncAutoStartCheck();
        ShowPage(null);
    }

    void OpenSettings()
    {
        SettingsNav.IsChecked = true;
        ShowTool(null);
    }

    void SyncAutoStartCheck()
    {
        AutoStartCheck.IsEnabled = AutoStart.Available;
        AutoStartCheck.IsChecked = AutoStart.Enabled;
        AutoStartNote.Text = !AutoStart.Available ? "Not available in --dry-run."
            : AutoStart.DisabledInTaskManager ? "Turned off in Task Manager. Turn it on here to start again."
            : "Starts quietly in the tray. Needed for repeating shutdowns and Theme Switch.";
    }

    void AutoStartCheck_Click(object sender, RoutedEventArgs e)
    {
        try { AutoStart.Set(AutoStartCheck.IsChecked == true); }
        catch (Exception ex) when (AutoStart.IsRegistryFailure(ex)) { }
        SyncAutoStartCheck();   // shows what Windows actually has
    }

    void CloseCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var toTray = CloseCombo.SelectedIndex != 1;
        if (Settings.CloseToTray == toTray) return;   // also fires when the page opens
        Settings.CloseToTray = toTray;
        Settings.Save();
    }

    void GitHub_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/RohanGupta15/keycaps") { UseShellExecute = true });

    // ---------- Window and tray ----------

    static string HiddenNoticeFile => Path.Combine(AppPaths.DataFolder, "tray-notice-shown");

    string? RunningNote => tools.Select(t => t.RunningNote).FirstOrDefault(n => n is not null);

    protected override void OnClosing(CancelEventArgs e)
    {
        // Close hides to the tray unless set to quit. A busy tool (a pending shutdown) always keeps it in the tray.
        if (!exiting && (Settings.CloseToTray || RunningNote is not null))
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized)
            HideToTray();
    }

    void HideToTray()
    {
        Hide();
        if (File.Exists(HiddenNoticeFile))
            return;
        tray.Notify("Keycaps is still running",
            RunningNote ?? "Open it from the tray, or right-click the tray icon to exit.");
        try
        {
            Directory.CreateDirectory(AppPaths.DataFolder);
            File.WriteAllText(HiddenNoticeFile, "");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var tool in tools)
            tool.Dispose();
        tray.Dispose();
        base.OnClosed(e);
    }

    void ExitApp()
    {
        exiting = true;
        Close();
    }
}
