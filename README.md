# Launcher

A minimal app launcher for Windows, in the spirit of Raycast: press a shortcut, type, hit Enter.
WinUI 3 on .NET 10, unpackaged, with the Windows App SDK bundled.

## What it does

- **The Windows key**, tapped on its own, opens and closes it in place of Start (Win+E, Win+L and the rest work
  as before; Ctrl+Esc or the Start button still open Start). It's centred on the monitor under the pointer.
  Esc, the shortcut again, or clicking anywhere else hides it. It has no taskbar button and no Alt+Tab entry.
- Lists every app in Start's **All apps**, desktop and Store apps alike (read from `shell:AppsFolder`),
  minus uninstallers and help files.
- Type to filter. Matching ranks exact, then prefix, then a word's prefix ("code"), every typed word
  ("studio code"), initials ("vsc", "ps" for PowerShell), substring, then letters in order ("ntpd").
  Apps you open often and recently rise; with nothing typed, they're listed first, then everything A–Z.
- **↑/↓** (or Ctrl+N/P, Ctrl+J/K) move, PgUp/PgDn jump, **Enter** opens, Esc clears and then hides.
- Apps with windows open are marked like on the taskbar, with a short grey line under the icon. **Enter** switches to a running app (to its last-used window, restored if
  minimized, on whichever virtual desktop); **Ctrl+Enter** starts a new one instead.
- The footer is Start's: your account picture (a menu headed by your name, email and organisation, then Account
  settings, Lock, Sign out), a ··· menu for the launcher (Launcher settings, Quit Launcher) and power (Sleep,
  Hibernate, Shut down, Restart; Sleep and Hibernate only while the PC supports them, checked each time it opens).
  It only shows text when something needs saying, such as the shortcut being taken.
- Built-in commands, found by typing: **Quit Launcher**, **Open Launcher Settings**,
  **Start Launcher with Windows** (On/Off), and power: **Lock**, **Sleep**, **Hibernate** (each only where
  available) and **Shut Down**, which asks first (Enter twice to shut down, Esc to back out).
- Single instance: starting it again shows the running one.

## Why it's fast

- It stays resident; the shortcut only shows a window that's already laid out (24–55ms from keypress
  to visible, measured). Started with `--background` (as at sign-in), it renders once off-screen so
  even the first open is instant.
- The results are reset while the window is hidden, so opening never shows a stale frame.
- The app list and icons are cached on disk (`apps.json`, `icons/` as raw pixels with nothing to decode),
  so they're there the moment the process starts; a fresh read of Start runs in the background each
  time it opens (at most once a minute). Icons older than a week are read again.
- The shortcut is registered on its own thread; shell work runs on dedicated STA threads (three for icons).
- Which apps are running is kept up to date in the background, from window events (`SetWinEventHook`), so
  opening never waits on it.

## Run it

```
dotnet run --project Launcher
dotnet test Launcher.Tests
```

On an ARM64 machine: `dotnet run --project Launcher -p:Platform=ARM64`

To build a copy to keep: `dotnet publish Launcher -c Release -o <folder>`, then run `Launcher.exe` from
there once. It adds itself to your startup apps pointing at wherever it runs from (turn that off with the
Start Launcher with Windows command).

## Settings

`%LOCALAPPDATA%\Launcher\settings.json`, written with the defaults on first run:

```json
{
  "Hotkey": "Win",
  "StartWithWindows": true
}
```

`Hotkey` is `Win` for the Windows key on its own, or modifiers (Alt, Ctrl, Shift, Win) and a key (A–Z, 0–9,
F1–F24, Space, Enter, Tab, `` ` ``), such as `Alt+Space`. Quit and start it again after changing it. If the
shortcut is taken (PowerToys Run defaults to Alt+Space), the launcher opens at start and says so in its footer.

`Win` works through a low-level keyboard hook, since `RegisterHotKey` can't take a key on its own: a tap of the
key (down and up with nothing pressed in between) opens the launcher, and an unassigned key (0xE8) is sent
before the key comes up so Windows doesn't open Start too. While an app running as administrator is in front,
Windows doesn't let the launcher send that key, so Start opens as usual.

## Layout

| File | What it does |
|---|---|
| `Program.cs` | Entry point; single instance; `--background` starts hidden |
| `App.xaml(.cs)` | Styles and theme brushes; starts the shortcut, the index and the window; crash log in `%LOCALAPPDATA%\Launcher` |
| `MainWindow.xaml(.cs)` | The window: borderless acrylic, show/hide/placement, search, results, keys, commands |
| `ResultItem.cs` | A row: name, icon or glyph, and its label on the right |
| `AppIndex.cs` | Reads Start's apps from `shell:AppsFolder` (with the program each shortcut starts) and opens them |
| `Account.cs` | Your name, email and picture (`Windows.System.User`), and organisation (the PC's Entra join, `NetGetAadJoinInformation`) |
| `AccountHeader.cs` | The top of the account menu: a disabled menu item templated (in `App.xaml`) as picture, name, email, organisation |
| `Power.cs` | Lock, sign out, sleep, hibernate, shut down and restart |
| `QueryBox.xaml(.cs)` | The search field. Its text is a TextBlock, because TextBox can't draw Segoe UI Variable Display (its edit engine falls back to Segoe UI); typing, caret, selection, clipboard, undo and the right-click menu are done here as TextBox does them |
| `RunningApps.cs` | Tracks which apps have windows open, as the taskbar does, and switches to them |
| `VirtualDesktops.cs` | Windows' `IVirtualDesktopManager`: brings the launcher to your desktop, finds windows on others |
| `AppIcons.cs` | Each app's icon from the shell, cached on disk |
| `HotKey.cs` | The global shortcut, on its own thread: `RegisterHotKey`, or a keyboard hook for the Windows key on its own |
| `ShellThread.cs` | A single-threaded apartment for shell COM calls |
| `AcrylicBackdrop.cs` | Acrylic that's always drawn as active, so it never flashes solid |
| `StartWithWindows.cs` | The launcher's line in the registry's `Run` key |
| `Native.cs` | Win32 helpers: taking the foreground, topmost, cloaking, sending keys |
| `NativeMethods.txt` | The Windows APIs used; [CsWin32](https://github.com/microsoft/CsWin32) generates their declarations at build time (`Windows.Win32.PInvoke`), so none are written by hand |
| `Core/` | UI-free logic, tested in `Launcher.Tests`: matching (`Matcher`), which app a window belongs to (`AppWindowMatcher`), ranking (`Ranking`), usage (`UsageBook`), the shortcut (`Shortcut`, `WinKeyTap`), placement, settings, the cached app list, the startup command |
