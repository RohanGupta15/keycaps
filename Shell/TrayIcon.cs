using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Keycaps;

/// <summary>System tray icon, shown for as long as the app runs. Each tool adds its own items to the menu.</summary>
sealed class TrayIcon : IDisposable
{
    readonly Forms.NotifyIcon icon;
    readonly Forms.ContextMenuStrip menu;
    readonly Forms.ToolStripItem exitItem;
    int toolItemsEnd;   // tools' items go after "Open Keycaps", in the order the tools were added

    public TrayIcon(Action open, Action openSettings, Action exit)
    {
        menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Keycaps", null, (_, _) => open());
        menu.Items.Add(new Forms.ToolStripSeparator());
        toolItemsEnd = menu.Items.Count;
        menu.Items.Add("Settings", null, (_, _) => openSettings());
        var autoStartItem = new Forms.ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleAutoStart())
        {
            Enabled = AutoStart.Available,
        };
        menu.Items.Add(autoStartItem);
        // Read on every open: it can also be switched in Task Manager while the app runs.
        menu.Opening += (_, _) =>
        {
            autoStartItem.Checked = AutoStart.Enabled;
            autoStartItem.Text = AutoStart.DisabledInTaskManager
                ? "Start with Windows (turned off in Task Manager)"
                : "Start with Windows";
        };
        menu.Items.Add(new Forms.ToolStripSeparator());
        exitItem = menu.Items.Add("Exit", null, (_, _) => exit());

        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/brand/shutdown-timer.ico")).Stream;
        icon = new Forms.NotifyIcon
        {
            Icon = new Icon(stream, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu,
            Text = "Keycaps",
            Visible = true,
        };
        icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
    }

    public void AddToolItems(IEnumerable<Forms.ToolStripItem> items)
    {
        var added = false;
        foreach (var item in items)
        {
            menu.Items.Insert(toolItemsEnd++, item);
            added = true;
        }
        if (added)
            menu.Items.Insert(toolItemsEnd++, new Forms.ToolStripSeparator());
    }

    void ToggleAutoStart()
    {
        // A blocked registry write (policy, antivirus) must not crash an app that may be holding a shutdown.
        try { AutoStart.Set(!AutoStart.Enabled); }
        catch (Exception e) when (AutoStart.IsRegistryFailure(e))
        {
            Notify("Couldn't change Start with Windows", "Windows didn't allow the change. You can set it in Task Manager → Startup apps.");
        }
    }

    /// <param name="exitNote">Why Exit leaves something behind, e.g. "the shutdown stays scheduled", or null.</param>
    public void Update(string status, string? exitNote)
    {
        var text = $"Keycaps: {status}";
        icon.Text = text.Length <= 127 ? text : text[..126] + "…"; // the tooltip's limit
        exitItem.Text = exitNote is null ? "Exit" : $"Exit ({exitNote})";
    }

    public void Notify(string title, string text) =>
        icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        icon.Visible = false;
        icon.Icon?.Dispose();
        icon.Dispose();
    }
}
