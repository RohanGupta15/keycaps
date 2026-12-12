using System.Windows;
using Forms = System.Windows.Forms;

namespace Keycaps;

/// <summary>One tool in Keycaps: a page in the window's menu, a section on the Settings page and items in the tray menu.</summary>
interface ITool : IDisposable
{
    string Title { get; }

    /// <summary>16 px icon for the menu.</summary>
    FrameworkElement Icon { get; }

    FrameworkElement Page { get; }

    /// <summary>Cards shown under the tool's name on the Settings page, or null.</summary>
    FrameworkElement? SettingsSection { get; }

    IEnumerable<Forms.ToolStripItem> TrayItems { get; }

    /// <summary>Short status for the tray tooltip.</summary>
    string TrayStatus { get; }

    /// <summary>
    /// Set while the tool needs Keycaps to keep running, e.g. a pending shutdown keeping the PC awake.
    /// The close button then always goes to the tray, and this is shown when it does.
    /// </summary>
    string? RunningNote { get; }

    /// <summary>Shown on the tray's Exit item while <see cref="RunningNote"/> is set, e.g. "the shutdown stays scheduled".</summary>
    string? ExitNote { get; }
}
