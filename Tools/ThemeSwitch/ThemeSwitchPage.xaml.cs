using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Keycaps;

// Switches Windows between light and dark on a schedule. Rather than timers, every check asks ThemePlanner
// which theme the schedule wants now and applies it once per scheduled period, so sleep, restarts and DST
// changes need no special handling, and a switch made by hand stays until the next scheduled one.
public partial class ThemeSwitchPage : UserControl, ITool
{
    readonly ShellWindow shell;
    readonly ThemeSwitchSettings settings = ThemeSwitchSettings.Load();
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly Forms.ToolStripMenuItem switchItem;
    readonly bool ready;   // false while the controls are filled in, so their change events don't save
    ThemePeriod period;

    public ThemeSwitchPage(ShellWindow shell)
    {
        this.shell = shell;
        InitializeComponent();

        foreach (var minutes in ThemeSwitchSettings.OffsetChoices)
        {
            SunriseCombo.Items.Add(DescribeOffset(minutes, "sunrise"));
            SunsetCombo.Items.Add(DescribeOffset(minutes, "sunset"));
        }
        for (var t = TimeSpan.Zero; t < TimeSpan.FromDays(1); t += TimeSpan.FromMinutes(15))
        {
            LightCombo.Items.Add(Clock(DateTime.Today + t));
            DarkCombo.Items.Add(Clock(DateTime.Today + t));
        }
        EnabledCheck.IsChecked = settings.Enabled;
        ScheduleCombo.SelectedIndex = (int)settings.Schedule;
        TargetCombo.SelectedIndex = (int)settings.Target;
        SunriseCombo.SelectedIndex = Array.IndexOf(ThemeSwitchSettings.OffsetChoices, settings.SunriseOffset);
        SunsetCombo.SelectedIndex = Array.IndexOf(ThemeSwitchSettings.OffsetChoices, settings.SunsetOffset);
        LightCombo.SelectedIndex = (int)(settings.LightAt.TotalMinutes / 15);
        DarkCombo.SelectedIndex = (int)(settings.DarkAt.TotalMinutes / 15);
        ready = true;

        switchItem = new Forms.ToolStripMenuItem("Switch to dark", null, (_, _) => SwitchNow());

        tick.Tick += (_, _) => Check();
        tick.Start();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.TimeChanged += OnTimeChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        shell.Activated += (_, _) => RefreshAutoStartBar();   // it may have been switched in Task Manager
        IsVisibleChanged += (_, _) => RefreshAutoStartBar();   // or on the Settings page

        Check();
    }

    // ---------- Switching ----------

    void Check()
    {
        period = ThemePlanner.Current(DateTime.UtcNow, settings, TimeZoneInfo.Local);
        // A failed write (policy, antivirus) leaves AppliedPeriod alone, so the next check tries again.
        if (settings.Enabled && settings.AppliedPeriod != period.SinceUtc && WindowsTheme.Apply(period.Dark, settings.Target))
        {
            settings.AppliedPeriod = period.SinceUtc;
            settings.Save();
        }
        Refresh();
    }

    /// <summary>Applies the schedule's theme now, as if a new period had started. For a changed setting.</summary>
    void ApplyNow()
    {
        settings.AppliedPeriod = null;
        settings.Save();
        Check();
    }

    void SwitchNow()
    {
        WindowsTheme.Apply(!WindowsTheme.IsDark(settings.Target), settings.Target);
        Refresh();
    }

    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(Check);
    }

    void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionUnlock) Dispatcher.BeginInvoke(Check);
    }

    void OnTimeChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        TimeZoneInfo.ClearCachedData();   // the time zone itself may have changed
        Check();
    });

    // Switched elsewhere (Settings app, or by us): update the button and status.
    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) Dispatcher.BeginInvoke(Refresh);
    }

    // ---------- Controls ----------

    void EnabledCheck_Click(object sender, RoutedEventArgs e)
    {
        settings.Enabled = EnabledCheck.IsChecked == true;
        ApplyNow();
    }

    void Setting_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!ready) return;
        settings.Schedule = (ThemeSchedule)ScheduleCombo.SelectedIndex;
        settings.Target = (ThemeTarget)TargetCombo.SelectedIndex;
        settings.SunriseOffset = ThemeSwitchSettings.OffsetChoices[SunriseCombo.SelectedIndex];
        settings.SunsetOffset = ThemeSwitchSettings.OffsetChoices[SunsetCombo.SelectedIndex];
        settings.LightAt = TimeSpan.FromMinutes(LightCombo.SelectedIndex * 15);
        settings.DarkAt = TimeSpan.FromMinutes(DarkCombo.SelectedIndex * 15);
        ApplyNow();
    }

    void SwitchNow_Click(object sender, RoutedEventArgs e) => SwitchNow();

    void TurnOnAutoStart_Click(object sender, RoutedEventArgs e)
    {
        try { AutoStart.Set(true); }
        catch (Exception ex) when (AutoStart.IsRegistryFailure(ex)) { }
        RefreshAutoStartBar();
    }

    void RefreshAutoStartBar() =>
        AutoStartBar.Visibility = settings.Enabled && AutoStart.Available && !AutoStart.Enabled
            ? Visibility.Visible : Visibility.Collapsed;

    // ---------- Display ----------

    void Refresh()
    {
        var custom = settings.Schedule == ThemeSchedule.CustomTimes;
        SunPanel.Visibility = custom ? Visibility.Collapsed : Visibility.Visible;
        CustomPanel.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;

        var isDark = WindowsTheme.IsDark(settings.Target);
        StatusText.Text = !settings.Enabled ? "Off. Turn on to switch between light and dark on a schedule."
            : DescribePeriod() + (isDark != period.Dark ? " You switched it by hand, so it stays until then." : "");

        var sun = ThemePlanner.SunToday(DateTime.UtcNow, TimeZoneInfo.Local);
        var place = TimeZoneLocations.For(TimeZoneInfo.Local).Name;
        SunText.Text = sun is { Rise: { } rise, Set: { } set }
            ? $"Today: sunrise {Clock(rise)}, sunset {Clock(set)}. Estimated for {place}, from your time zone."
            : $"The sun doesn't {(sun.PolarDay ? "set" : "rise")} today in {place}, estimated from your time zone.";

        SwitchNowButton.Content = switchItem.Text = isDark ? "Switch to light now" : "Switch to dark now";
        RefreshAutoStartBar();
        shell.RefreshTray();
    }

    string DescribePeriod()
    {
        var now = period.Dark ? "Dark" : "Light";
        if (period.NextUtc is not { } next)
            return $"{now} for now: the sun doesn't {(period.Dark ? "rise" : "set")} in the coming days.";
        var at = TimeZoneInfo.ConvertTimeFromUtc(next, TimeZoneInfo.Local);
        return $"{now} now. {(period.Dark ? "Light" : "Dark")} at {Clock(at)}{(at.Date == DateTime.Today ? "" : " tomorrow")}.";
    }

    static string DescribeOffset(int minutes, string sunEvent) => minutes switch
    {
        0 => $"At {sunEvent}",
        -60 or 60 => $"1 hour {(minutes < 0 ? "before" : "after")} {sunEvent}",
        _ => $"{Math.Abs(minutes)} min {(minutes < 0 ? "before" : "after")} {sunEvent}",
    };

    static string Clock(DateTime t) => t.ToString("h:mm tt", CultureInfo.InvariantCulture);

    // ---------- ITool ----------

    public string Title => "Theme Switch";
    public FrameworkElement Icon => new Viewbox { Width = 16, Height = 16, Child = (UIElement)FindResource("ThemeSwitchIcon") };
    public FrameworkElement Page => this;
    public FrameworkElement? SettingsSection => null;
    public IEnumerable<Forms.ToolStripItem> TrayItems => [switchItem];

    public string TrayStatus => !settings.Enabled ? "Theme Switch off"
        : $"Theme: {(period.Dark ? "dark" : "light")}" + (period.NextUtc is { } next
            ? $" until {Clock(TimeZoneInfo.ConvertTimeFromUtc(next, TimeZoneInfo.Local))}" : "");

    public string? RunningNote => settings.Enabled ? "It switches between light and dark on your schedule while it runs." : null;
    public string? ExitNote => settings.Enabled ? "theme switching stops" : null;

    public void Dispose()
    {
        tick.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.TimeChanged -= OnTimeChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
