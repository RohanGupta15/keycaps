<p align="center">
  <img alt="" src="brand/keycaps-symbol.svg" height="96">
</p>

<h1 align="center">Keycaps</h1>

<p align="center">
  <strong>Small Windows 11 tools that each do one thing well.</strong><br>
  A lighter take on PowerToys: one tray app, one key per tool.
</p>

<p align="center">
  <img alt="Platform: Windows 11" src="https://img.shields.io/badge/platform-Windows%2011-0078D4">
  <img alt=".NET 9" src="https://img.shields.io/badge/.NET-9-512BD4">
  <img alt="UI: WPF + Fluent" src="https://img.shields.io/badge/UI-WPF%20%2B%20Fluent-357DD0">
</p>

## Contents

- [Tools](#tools)
- [Install](#install)
- [Usage](#usage)
- [How it works](#how-it-works)
- [Known limitations](#known-limitations)
- [Build from source](#build-from-source)
- [Releasing](#releasing)
- [Project structure](#project-structure)
- [Roadmap](#roadmap)
- [License](#license)

## Tools

| | Tool | What it does |
|---|---|---|
| <img src="brand/shutdown-timer-symbol.svg" width="32" alt=""> | [Shutdown Timer](#shutdown-timer) | Turns off your PC at the time you choose, once or on chosen days |
| <img src="brand/theme-switch-symbol.svg" width="32" alt=""> | [Theme Switch](#theme-switch) | Switches Windows between light and dark at sunrise and sunset, or at set times |

Both live in one window (a menu on the left, one page per tool) and one tray icon.

### Shutdown Timer

- **Pick a clock time, not a duration.** Set 3:00 AM and it shuts down at 3:00 AM. If that time has already passed today, it's set for tomorrow.
- **Repeat on chosen days:** every day, weekdays or any days you pick. **Skip this one** skips a single night, and 5 minutes before each shutdown the window pops up so you can snooze it for 15 minutes.
- **Quick set:** in 30 minutes, 1 hour or 2 hours.
- **Live countdown** with a progress ring once a shutdown is scheduled, and one click to cancel.
- **Survives closing the app.** Windows holds the shutdown, not the app.
- **Keeps the PC awake until then.** While a shutdown is pending, the app holds a power request so Windows doesn't idle into sleep, and closing the window keeps it in the system tray.
- **Handles sleep.** After the PC wakes, it checks the clock and corrects Windows' countdown. If the shutdown time passed while the PC was asleep, it either shuts down after a 60-second warning (if it's within 10 minutes) or tells you it was skipped. It never powers off hours later when you open the lid.

### Theme Switch

- **Light by day, dark by night:** switches Windows between light and dark at sunrise and sunset, or at times you pick. Sunrise and sunset can be shifted up to an hour either way.
- **No setup:** sunrise and sunset are estimated offline from your time zone, so there's no location permission and no internet needed.
- **Switch it yourself any time** with **Switch to dark/light now** (page or tray menu). Your choice stays until the next scheduled switch.
- **Apps, Windows or both:** switch app windows, the taskbar and Start, or both.

### Everywhere

- **Start with Windows** (Settings or the tray menu): Keycaps starts quietly in the tray. No admin rights needed.
- **Settings** (in the window's menu, or the tray menu): Start with Windows, what the close button does, and how long before a shutdown to warn (Off, 1, 5, 10 or 15 minutes).
- **Native Windows 11 look:** Fluent controls, a Mica Alt backdrop and a custom title bar. Follows your light or dark theme.

## Install

1. Download `Keycaps-vX.Y.Z-win-x64.exe` from the latest [release](../../releases/latest).
2. Install the [.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/9.0) if you don't already have it.
3. Run the exe. It's a single file and needs no installer.

The exe isn't code-signed, so Windows SmartScreen may warn the first time you run it.

**Coming from Shutdown Timer v1 or v2?** Exit it from its tray icon, then start Keycaps. Your schedule and settings come along, and Keycaps takes over its Start with Windows entry. You can delete the old exe afterwards.

## Usage

### Shutdown Timer

| To | Do |
|---|---|
| Set the time | Use the chevrons above and below the hour, minute and AM/PM, or scroll over them |
| Set it relative to now | Pick **In 30 min**, **In 1 hour** or **In 2 hours** |
| Repeat it | Pick days under **Repeat** before scheduling. None picked means once |
| Schedule | **Schedule shutdown**, or press Enter |
| Skip one night | **Skip this one**, or **Skip next shutdown** in the tray menu |
| Put it off | **Snooze 15 min** in the warning 5 minutes before |
| Cancel | **Cancel shutdown**. This also stops a repeat |
| Change settings | **Settings** in the window's menu or the tray menu |

Closing or minimizing the window moves the app to the system tray, where it keeps the PC awake while a shutdown is pending. Click the tray icon to reopen it, or right-click for **Cancel shutdown** and **Exit**. To make the close button quit instead, change it in **Settings**. With a shutdown pending it still goes to the tray.

> [!WARNING]
> At the scheduled time, Windows closes open apps **without asking you to save**. Save your work first.

### Theme Switch

| To | Do |
|---|---|
| Turn it on | **Switch automatically** on the Theme Switch page |
| Follow the sun | Pick **Sunrise to sunset**, then move either switch up to an hour earlier or later |
| Use set times | Pick **Custom times**, then the times for light and dark |
| Choose what switches | Under **Switch**: apps and Windows, apps only, or Windows only (taskbar, Start) |
| Switch now | **Switch to dark/light now** on the page or in the tray menu. It stays until the next scheduled switch |

While switching is on, closing the window keeps Keycaps in the tray so it can keep switching.

## How it works

- Scheduling runs Windows' own `shutdown /s /t <seconds> /d p:0:0`, with the seconds counted to the chosen time. Cancelling runs `shutdown /a`.
- **Staying awake:** while a shutdown is pending, the app holds a `PowerRequestSystemRequired` power request (`PowerSetRequest`). It shows up in `powercfg /requests`, run from an administrator terminal.
- **Sleep:** `shutdown /t` counts seconds, and the count pauses while the PC sleeps. So after every resume, the app compares the clock with the target, which is the source of truth. It detects a resume from Windows' resume event or a gap between its 1-second ticks, since apps don't always get the event on Modern Standby. It then re-arms the countdown, shuts down late with a warning, or reports a skipped shutdown. The rules live in [`ShutdownPlanner.cs`](Tools/ShutdownTimer/ShutdownPlanner.cs).
- **Repeating:** after each shutdown, the app has to start with Windows to set up the next one. If Start with Windows is off, the window offers to turn it on. Countdowns are measured in UTC, so a daylight-saving change doesn't move a shutdown by an hour.
- Settings are saved to `%LOCALAPPDATA%\Keycaps\settings.json`. A missing or broken file falls back to the defaults.
- The chosen time is saved to `%LOCALAPPDATA%\Keycaps\scheduled.txt`, so the app can pick the schedule up again after a restart or sleep. If Windows restarted after the target, the shutdown already happened and the saved time is simply dropped.
- **Start with Windows** adds `"<exe>" --background` to `HKCU\...\CurrentVersion\Run` as `Keycaps`, and updates the path if the exe moves. If you turn it off in Task Manager → Startup apps, the tray menu says so. `--dry-run` never touches it.
- **Coming from Shutdown Timer v1 or v2:** on first run Keycaps copies `%LOCALAPPDATA%\ShutdownTimer` to `%LOCALAPPDATA%\Keycaps` (schedule and settings) and replaces the old `ShutdownTimer` Start with Windows entry with its own, keeping a Task Manager "disabled". If the old app is still running, Keycaps asks you to exit it first, so a shutdown is never scheduled twice.
- The window applies the Mica Alt backdrop through `DwmSetWindowAttribute` and draws its own title bar.

- **Theme Switch** writes the same two values as Settings → Personalization → Colors (`AppsUseLightTheme`, `SystemUsesLightTheme` under `HKCU\...\Themes\Personalize`) and broadcasts `WM_SETTINGCHANGE` ("ImmersiveColorSet") so open windows repaint. Every 30 seconds, and after waking or unlocking, it asks [`ThemePlanner`](Tools/ThemeSwitch/ThemePlanner.cs) which theme the schedule wants and when that period began, and applies it once per period. That's why sleep and restarts need no special handling, and why a switch made by hand is kept. Sunrise and sunset come from the sunrise equation ([`SunTimes.cs`](Tools/ThemeSwitch/SunTimes.cs)) for a city picked per Windows time zone ([`TimeZoneLocations.cs`](Tools/ThemeSwitch/TimeZoneLocations.cs)). Its settings are in `%LOCALAPPDATA%\Keycaps\themeswitch.json`.

## Known limitations

- **The PC has to be awake to shut down.** No app can stop you from sleeping the PC: Windows ends power requests when you close the lid, press the power button or choose **Sleep**. In that case the shutdown is skipped, or runs late (within 10 minutes) after the PC wakes.
- **On battery, keeping the PC awake only goes so far.** On Modern Standby laptops running on battery, Windows ends the power request 5 minutes after the sleep timeout. Plug in for a shutdown that's hours away.
- **Waking the PC to shut it down isn't supported.** That would need wake timers, which can be turned off in power settings (they are on the development laptop) and aren't a dependable wake source on Modern Standby PCs.
- **Apps aren't asked to save.** See the warning above.
- **Theme Switch estimates sunrise and sunset from your time zone**, using one city per zone (New Delhi for India Standard Time, for example). In wide time zones that can be an hour or more off. Use the offsets, or custom times, to correct it.
- **Tested on Windows 11 only.** On older builds without the Mica API, the window falls back to a solid background (untested).

## Build from source

**Prerequisites:** Windows 10 or 11 and the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```powershell
git clone https://github.com/RohanGupta15/keycaps.git
cd keycaps
dotnet run -c Release
```

To build the same single-file exe as the releases:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

### Testing

```powershell
dotnet test tests/Keycaps.Tests/Keycaps.Tests.csproj
```

Run the app with `--dry-run` to try scheduling, sleep handling, theme switching and the tray without shutting anything down or changing your theme. In that mode it logs the `shutdown` commands and theme changes it would make to `%LOCALAPPDATA%\Keycaps-dryrun\dry-run.log`, and keeps its own schedule there:

```powershell
dotnet run -c Release -- --dry-run
```

## Releasing

The version lives in `<Version>` in [`Keycaps.csproj`](Keycaps.csproj). When a change merged to `main` raises the **major** version above the highest released `vN.x.x` tag (for example `1.4.2` → `2.0.0`), the [Release workflow](.github/workflows/release.yml) builds the exe and publishes a GitHub Release with it. Minor and patch bumps don't release.

If the `RELEASE_TOKEN` secret (a fine-grained PAT with **Contents: Read and write** on this repo) is set, releases are created under its owner's name. Otherwise they're created by `github-actions[bot]`.

## Project structure

```
keycaps/
├─ App.xaml(.cs)                 app entry: single instance, --dry-run, migration, shared styles
├─ Keycaps.csproj                version, icon, build settings
├─ Shell/                        what every tool shares
│  ├─ ShellWindow.xaml(.cs)      window: Mica Alt chrome, menu of tools, Settings page, close to tray
│  ├─ ITool.cs                   what a tool gives the shell: page, settings cards, tray items, status
│  ├─ TrayIcon.cs                system tray icon and menu
│  ├─ AutoStart.cs               Start with Windows (Run key)
│  ├─ Settings.cs                user settings (settings.json)
│  ├─ AppPaths.cs                data folder, --dry-run
│  └─ Migration.cs               carries a Shutdown Timer v1/v2 install over (unit-tested)
├─ Tools/ShutdownTimer/
│  ├─ ShutdownTimerPage.xaml(.cs) scheduling UI and sleep handling
│  ├─ ShutdownPlanner.cs         what to do after sleep or restart (unit-tested)
│  ├─ KeepAwake.cs               power request that keeps the PC awake
│  └─ ShutdownCommand.cs         runs shutdown.exe (or logs it in --dry-run)
├─ Tools/ThemeSwitch/
│  ├─ ThemeSwitchPage.xaml(.cs)  schedule UI, checks and switching
│  ├─ ThemePlanner.cs            which theme the schedule wants now (unit-tested)
│  ├─ SunTimes.cs                sunrise and sunset, offline (unit-tested)
│  ├─ TimeZoneLocations.cs       a city for each Windows time zone
│  ├─ WindowsTheme.cs            reads and sets light/dark mode (or logs it in --dry-run)
│  └─ ThemeSwitchSettings.cs     its settings (themeswitch.json)
├─ tests/                        xUnit tests
├─ brand/                        logo kit: SVG masters, .ico, PNGs, guidelines
│  └─ build/                     scripts that regenerate the kit
├─ docs/screenshots/             images used in this README
└─ .github/workflows/            release automation
```

## Roadmap

Keycaps is meant to grow into a set of small, single-purpose Windows utilities, in the spirit of PowerToys. Each tool gets its own key icon in a shared style; see the [brand guidelines](brand/GUIDELINES.md#suite-system-for-future-tools).

## License

No license has been chosen yet. Until one is added, all rights are reserved by the author.
