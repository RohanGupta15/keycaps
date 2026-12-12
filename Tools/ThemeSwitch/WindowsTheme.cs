using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Keycaps;

/// <summary>
/// Reads and sets Windows' light/dark mode: the same two per-user values that Settings → Personalization → Colors
/// writes (no admin rights needed), then tells open windows so they repaint without signing out.
/// </summary>
static class WindowsTheme
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    const string AppsValue = "AppsUseLightTheme";       // app windows
    const string SystemValue = "SystemUsesLightTheme";  // taskbar, Start, notifications

    /// <summary>Whether the part of Windows this target covers is dark now. For both, the apps setting decides.</summary>
    public static bool IsDark(ThemeTarget target)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        var value = target == ThemeTarget.System ? SystemValue : AppsValue;
        return key?.GetValue(value) is int light && light == 0;
    }

    /// <summary>Returns false if Windows didn't allow the change.</summary>
    public static bool Apply(bool dark, ThemeTarget target)
    {
        if (AppPaths.DryRun)
        {
            AppPaths.LogDryRun($"theme {(dark ? "dark" : "light")} ({target})");
            return true;
        }
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            var light = dark ? 0 : 1;
            if (target != ThemeTarget.System) key.SetValue(AppsValue, light, RegistryValueKind.DWord);
            if (target != ThemeTarget.Apps) key.SetValue(SystemValue, light, RegistryValueKind.DWord);
        }
        catch (Exception e) when (AutoStart.IsRegistryFailure(e))
        {
            return false;
        }
        // Explorer and apps listen for this; a hung window must not hold up the switch, so it runs off the UI thread.
        Task.Run(() => SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, IntPtr.Zero, "ImmersiveColorSet",
            SMTO_ABORTIFHUNG, 1000, out _));
        return true;
    }

    static readonly IntPtr HWND_BROADCAST = new(0xffff);
    const uint WM_SETTINGCHANGE = 0x001A;
    const uint SMTO_ABORTIFHUNG = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, string lParam,
        uint flags, uint timeoutMs, out IntPtr result);
}
