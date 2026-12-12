using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Keycaps;

// Schedules the shutdown with Windows' own `shutdown /s /t <seconds>`, so it still happens if this
// app exits. While a shutdown is pending the app also keeps the PC awake (from the tray), and
// because Windows' countdown pauses while the PC sleeps, it re-checks the wall clock after every
// resume and corrects the countdown (see ShutdownPlanner).
public partial class ShutdownTimerPage : UserControl, ITool
{
    static string StateFile => Path.Combine(AppPaths.DataFolder, "scheduled.txt");

    const double RingSize = 232, RingStroke = 8;

    /// <summary>A gap this long between 1-second ticks means the PC (or this process) was suspended.</summary>
    static readonly TimeSpan ResumeGap = TimeSpan.FromSeconds(5);

    readonly ShellWindow shell;
    readonly Settings settings;
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly KeepAwake keepAwake = new();
    readonly Forms.ToolStripItem skipItem, cancelItem;

    int hour12 = 3;   // 1..12
    int minute;       // 0..59
    bool pm;
    DateTime? scheduledAt;
    DateTime scheduledFrom;   // when it was scheduled, for the progress ring
    DateTime? lateFor;        // original target, while running a late shutdown after sleep
    int repeatDays;           // ShutdownPlanner day mask: picked in the window, saved with the schedule. 0 = once
    TimeSpan repeatTime;      // time of day of the repeating schedule (a snoozed target may differ)
    bool warned;              // the heads-up before this target was shown
    DateTime lastTickUtc = DateTime.UtcNow;

    public ShutdownTimerPage(ShellWindow shell)
    {
        this.shell = shell;
        settings = shell.Settings;
        InitializeComponent();

        PageRoot.Children.Remove(SettingsCards);
        SettingsSection = SettingsCards;
        WarnCombo.SelectedIndex = Array.IndexOf(Settings.WarnChoices, settings.WarnMinutes);

        skipItem = new Forms.ToolStripMenuItem("Skip next shutdown", null, (_, _) => SkipNext()) { Visible = false };
        cancelItem = new Forms.ToolStripMenuItem("Cancel shutdown", null, (_, _) => CancelShutdown());

        tick.Tick += (_, _) => OnTick();
        tick.Start();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        LoadState();
        SyncDayChips();
        shell.Activated += (_, _) => RefreshAutoStartBar();   // it may have been switched in Task Manager
        IsVisibleChanged += (_, _) => RefreshAutoStartBar();   // or on the Settings page
        if (scheduledAt is not null)
            Resync();   // the PC may have slept, or restarted, while the app was closed
        else
            OnScheduleChanged();
    }

    // Windows' last boot time. The tick count keeps counting through sleep, so this stays stable.
    static DateTime LastBoot => DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);

    // ---------- Time picking ----------

    TimeSpan PickedTime => new((hour12 % 12) + (pm ? 12 : 0), minute, 0);

    // Next occurrence of the picked clock time on a picked day; once means today if still ahead, otherwise tomorrow.
    DateTime NextOccurrence() =>
        ShutdownPlanner.NextRepeat(DateTime.Now, PickedTime, repeatDays == 0 ? ShutdownPlanner.EveryDay : repeatDays);

    void Day_Click(object sender, RoutedEventArgs e)
    {
        repeatDays ^= 1 << int.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture);
        Refresh();
    }

    void SyncDayChips()
    {
        foreach (var chip in DayChips.Children.OfType<ToggleButton>())
            chip.IsChecked = (repeatDays >> int.Parse((string)chip.Tag, CultureInfo.InvariantCulture) & 1) != 0;
    }

    void SetPicked(DateTime t)
    {
        pm = t.Hour >= 12;
        hour12 = t.Hour % 12 == 0 ? 12 : t.Hour % 12;
        minute = t.Minute;
    }

    void Step(string segment, int delta)
    {
        switch (segment)
        {
            case "hour": hour12 = Wrap(hour12 - 1 + delta, 12) + 1; break;
            case "minute": minute = Wrap(minute + delta, 60); break;
            case "ampm": pm = !pm; break;
        }
        Refresh();
    }

    static int Wrap(int value, int size) => ((value % size) + size) % size;

    void Step_Click(object sender, RoutedEventArgs e)
    {
        var parts = ((string)((FrameworkElement)sender).Tag).Split(':');
        Step(parts[0], int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    void Segment_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        Step((string)((FrameworkElement)sender).Tag, e.Delta > 0 ? 1 : -1);
        e.Handled = true;
    }

    void Preset_Click(object sender, RoutedEventArgs e)
    {
        var minutes = int.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture);
        // Round up to the next whole minute so the preview never reads "29m 59s".
        var t = DateTime.Now.AddMinutes(minutes);
        SetPicked(t.AddSeconds(60 - t.Second));
        Refresh();
    }

    // ---------- Display ----------

    void OnTick()
    {
        var nowUtc = DateTime.UtcNow;
        var gap = nowUtc - lastTickUtc;
        lastTickUtc = nowUtc;

        // Works even when Windows doesn't send this app a resume notification (Modern Standby).
        if (gap > ResumeGap && scheduledAt is not null)
            Resync();
        // Safety net: Windows should have shut down by now, so its countdown was off.
        else if (scheduledAt is { } at && DateTime.Now - at > TimeSpan.FromSeconds(15))
            Resync();
        else if (scheduledAt is { } due && !warned && lateFor is null
                 && due > DateTime.Now && due - DateTime.Now <= HeadsUp)
            WarnShortly(due);

        Refresh();
    }

    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (e.Mode == PowerModes.Resume && scheduledAt is not null)
            Resync();
        Refresh();   // StatusChange: plugged in or unplugged
    });

    void Refresh()
    {
        HourText.Text = hour12.ToString("00", CultureInfo.InvariantCulture);
        MinuteText.Text = minute.ToString("00", CultureInfo.InvariantCulture);
        AmPmText.Text = pm ? "PM" : "AM";

        var next = NextOccurrence();
        PreviewText.Text = $"{DayWord(next)} · in {FormatSpan(next - DateTime.Now)}";
        RepeatText.Text = ShutdownPlanner.DescribeDays(repeatDays);

        if (scheduledAt is { } t)
        {
            IdlePanel.Visibility = Visibility.Collapsed;
            ScheduledPanel.Visibility = Visibility.Visible;

            var left = t - DateTime.Now;
            CountdownText.Text = FormatCountdown(left);
            TargetText.Text = $"{Clock(t)} · {DayWord(t)}";

            var total = (t - scheduledFrom).TotalSeconds;
            ProgressArc.Data = RingArc(total > 0 ? left.TotalSeconds / total : 1);

            ScheduledTitle.Text = lateFor is not null ? "Shutting down"
                : repeatDays != 0 ? $"Shutdown · {ShutdownPlanner.DescribeDays(repeatDays)}"
                : "Shutdown scheduled";
            SkipButton.Visibility = repeatDays != 0 && lateFor is null ? Visibility.Visible : Visibility.Collapsed;
            if (lateFor is { } missed)
                SetAwakeStatus("", $"Your PC was asleep at {Clock(missed)}", caution: false);
            else if (SystemParameters.PowerLineStatus == PowerLineStatus.Offline)
                SetAwakeStatus("", "On battery: plug in so your PC stays awake", caution: true);
            else if (keepAwake.IsHeld)
                SetAwakeStatus("", "Keeping your PC awake until then", caution: false);
            else
                SetAwakeStatus("", "Couldn't keep your PC awake", caution: true);
        }
        else
        {
            IdlePanel.Visibility = Visibility.Visible;
            ScheduledPanel.Visibility = Visibility.Collapsed;
        }
    }

    // ---------- Settings ----------

    /// <summary>A warning time of Off (0) never fires: a target is never 0 minutes or less ahead and still in the future.</summary>
    TimeSpan HeadsUp => TimeSpan.FromMinutes(settings.WarnMinutes);

    void WarnCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WarnCombo.SelectedIndex < 0) return;
        var minutes = Settings.WarnChoices[WarnCombo.SelectedIndex];
        if (settings.WarnMinutes == minutes) return;   // also fires when the page opens
        settings.WarnMinutes = minutes;
        settings.Save();
    }

    void SetAwakeStatus(string glyph, string text, bool caution)
    {
        AwakeIcon.Text = glyph;
        AwakeText.Text = text;
        AwakeIcon.SetResourceReference(TextBlock.ForegroundProperty,
            caution ? "SystemFillColorCautionBrush" : "TextFillColorSecondaryBrush");
    }

    // Clockwise arc from 12 o'clock covering `fraction` of the ring (the time remaining).
    static Geometry RingArc(double fraction)
    {
        fraction = Math.Clamp(fraction, 0.0005, 0.9999);
        double r = (RingSize - RingStroke) / 2, c = RingSize / 2;
        double angle = fraction * 2 * Math.PI;
        var start = new Point(c, c - r);
        var end = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));

        var figure = new PathFigure { StartPoint = start, IsFilled = false };
        figure.Segments.Add(new ArcSegment(end, new Size(r, r), 0, fraction > 0.5, SweepDirection.Clockwise, true));
        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        return geometry;
    }

    static string Clock(DateTime t) => t.ToString("h:mm tt", CultureInfo.InvariantCulture);

    static string DayWord(DateTime t) =>
        t.Date == DateTime.Today ? "Today" :
        t.Date == DateTime.Today.AddDays(1) ? "Tomorrow" :
        t.ToString("dddd", CultureInfo.CurrentCulture);

    // ---------- Scheduling ----------

    void Schedule_Click(object sender, RoutedEventArgs e)
    {
        repeatTime = PickedTime;
        if (Arm(NextOccurrence()))
            MissedBar.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Replaces any pending shutdown with one at <paramref name="target"/>. The delay is counted in UTC,
    /// so a DST change between now and then doesn't move the shutdown by an hour.
    /// </summary>
    bool Arm(DateTime target)
    {
        var now = DateTime.Now;
        ShutdownCommand.Abort();   // replace any shutdown that is already pending
        var (code, output) = ShutdownCommand.Schedule(target.ToUniversalTime() - DateTime.UtcNow, target);
        if (code != 0)
        {
            // The old shutdown was already cancelled above, so nothing is pending now.
            ClearState();
            OnScheduleChanged();
            MessageBox.Show(shell, $"Windows refused to schedule the shutdown (code {code}).\n\n{output}",
                "Shutdown Timer", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        scheduledAt = target;
        scheduledFrom = now;
        lateFor = null;
        warned = target - now <= HeadsUp;   // set this close: the user already knows
        WarningBar.Visibility = Visibility.Collapsed;
        SaveState();
        OnScheduleChanged();
        return true;
    }

    void ArmNextRepeat(DateTime after) => Arm(ShutdownPlanner.NextRepeat(after, repeatTime, repeatDays));

    void Cancel_Click(object sender, RoutedEventArgs e) => CancelShutdown();

    void CancelShutdown()
    {
        ShutdownCommand.Abort();
        ClearState();
        repeatDays = 0;   // cancel stops the repeat too; Skip is for one occurrence
        SyncDayChips();
        OnScheduleChanged();
    }

    void Skip_Click(object sender, RoutedEventArgs e) => SkipNext();

    void SkipNext()
    {
        if (repeatDays != 0 && scheduledAt is { } t)
            ArmNextRepeat(t);
    }

    void Snooze_Click(object sender, RoutedEventArgs e) => Arm(DateTime.Now + ShutdownPlanner.Snooze);

    void WarnShortly(DateTime due)
    {
        warned = true;
        WarningText.Text = $"Your PC shuts down at {Clock(due)}. Save your work, or snooze it for {ShutdownPlanner.Snooze.TotalMinutes:0} minutes.";
        WarningBar.Visibility = Visibility.Visible;
        shell.ShowTool(this, toFront: true);   // the warning and its Snooze live on this page
        shell.Notify($"Shutting down at {Clock(due)}", "Open Keycaps to cancel or snooze.");
    }

    // Repeating needs the app to start with Windows: after each shutdown, that's what sets up the next one.
    void RefreshAutoStartBar() =>
        AutoStartBar.Visibility = repeatDays != 0 && scheduledAt is not null && AutoStart.Available && !AutoStart.Enabled
            ? Visibility.Visible : Visibility.Collapsed;

    void TurnOnAutoStart_Click(object sender, RoutedEventArgs e)
    {
        try { AutoStart.Set(true); }
        catch (Exception ex) when (AutoStart.IsRegistryFailure(ex)) { }
        RefreshAutoStartBar();
    }

    /// <summary>
    /// Brings Windows' countdown back in line with the wall clock. Called after the PC resumes, when
    /// the app starts with a saved schedule, and when the target is overdue.
    /// </summary>
    void Resync()
    {
        if (scheduledAt is not { } target)
            return;

        var now = DateTime.Now;
        var plan = ShutdownPlanner.Decide(DateTime.UtcNow, target.ToUniversalTime(), LastBoot.ToUniversalTime());
        switch (plan.Action)
        {
            case PlanAction.Rearm:
                ShutdownCommand.Abort();
                ShutdownCommand.Schedule(plan.Delay, target);
                break;

            case PlanAction.ShutDownSoon:
                // Missed by a little while asleep: shut down after a warning the user can cancel.
                ShutdownCommand.Abort();
                var soon = now + plan.Delay;
                ShutdownCommand.Schedule(plan.Delay, soon);
                lateFor ??= target;
                WarningBar.Visibility = Visibility.Collapsed;   // the late-shutdown status replaces it
                scheduledAt = soon;
                scheduledFrom = now;
                SaveState();
                shell.ShowTool(this);
                break;

            case PlanAction.Missed:
                // Too late to surprise the user with a shutdown: cancel the stale countdown and say so.
                ShutdownCommand.Abort();
                ClearState();
                var missed = lateFor ?? target;
                var when = missed.Date == DateTime.Today ? "today"
                    : missed.Date == DateTime.Today.AddDays(-1) ? "yesterday"
                    : "on " + missed.ToString("dddd", CultureInfo.CurrentCulture);
                MissedText.Text = $"Your PC was asleep at {Clock(missed)} {when}, so it didn't shut down.";
                if (repeatDays != 0)
                {
                    shell.Notify("Shutdown skipped", MissedText.Text);
                    ArmNextRepeat(now);
                    return;
                }
                MissedBar.Visibility = Visibility.Visible;
                shell.ShowTool(this);
                break;

            case PlanAction.AlreadyDone:
                // Windows restarted after the target: the shutdown happened. Forget it, or set up the next one.
                ClearState();
                if (repeatDays != 0)
                {
                    ArmNextRepeat(now);
                    return;
                }
                break;
        }
        OnScheduleChanged();
    }

    /// <summary>Keep-awake request and tray icon follow whether a shutdown is pending.</summary>
    void OnScheduleChanged()
    {
        if (scheduledAt is { } t)
        {
            keepAwake.Hold($"Shutdown Timer: keeping the PC awake for a shutdown at {Clock(t)}");
        }
        else
        {
            lateFor = null;
            keepAwake.Release();
        }
        skipItem.Visible = repeatDays != 0 && scheduledAt is not null;
        cancelItem.Enabled = scheduledAt is not null;
        shell.RefreshTray();
        RefreshAutoStartBar();
        Refresh();
    }

    void DismissMissed_Click(object sender, RoutedEventArgs e) => MissedBar.Visibility = Visibility.Collapsed;

    // ---------- ITool ----------

    public string Title => "Shutdown Timer";
    public FrameworkElement Icon => new Viewbox { Width = 16, Height = 16, Child = (UIElement)FindResource("ShutdownTimerIcon") };
    public FrameworkElement Page => this;
    public FrameworkElement? SettingsSection { get; }
    public IEnumerable<Forms.ToolStripItem> TrayItems => [skipItem, cancelItem];

    public string TrayStatus => scheduledAt is { } t
        ? repeatDays != 0 ? $"Next shutdown {t:ddd} {Clock(t)}" : $"Shutdown at {Clock(t)}"
        : "No shutdown scheduled";

    public string? RunningNote => scheduledAt is { } t
        ? $"It's keeping your PC awake for the shutdown at {Clock(t)}. Open it from the tray to cancel."
        : null;

    public string? ExitNote => scheduledAt is not null ? "the shutdown stays scheduled" : null;

    public void Dispose()
    {
        tick.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        keepAwake.Dispose();
    }

    // ---------- Persistence: "<scheduledAt>|<scheduledFrom>|<repeatDays>|<repeatTime>" ----------

    void LoadState()
    {
        try
        {
            var parts = File.ReadAllText(StateFile).Trim().Split('|');
            if (!TryParseDate(parts[0], out var at))
            {
                ClearState();
                return;
            }
            // Past targets are kept too: Resync decides whether they were done, are due, or were missed.
            scheduledAt = at;
            scheduledFrom = parts.Length > 1 && TryParseDate(parts[1], out var from) ? from : DateTime.Now;
            SetPicked(at);
            // Files from before repeating have no repeat fields: a one-off schedule.
            if (parts.Length > 3 && int.TryParse(parts[2], CultureInfo.InvariantCulture, out var days)
                && TimeSpan.TryParse(parts[3], CultureInfo.InvariantCulture, out var time)
                && days is > 0 and <= ShutdownPlanner.EveryDay)
            {
                repeatDays = days;
                repeatTime = time;
                SetPicked(at.Date + time);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static bool TryParseDate(string s, out DateTime value) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);

    void SaveState()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
        File.WriteAllText(StateFile, string.Create(CultureInfo.InvariantCulture,
            $"{scheduledAt!.Value:o}|{scheduledFrom:o}|{repeatDays}|{repeatTime:c}"));
    }

    void ClearState()
    {
        scheduledAt = null;
        try { File.Delete(StateFile); } catch (IOException) { }
    }

    static string FormatSpan(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}h {span.Minutes:D2}m"
            : $"{span.Minutes}m {span.Seconds:D2}s";
    }

    static string FormatCountdown(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:D2}:{span.Seconds:D2}"
            : $"{span.Minutes}:{span.Seconds:D2}";
    }
}
