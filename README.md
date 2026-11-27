# Launcher

A minimal app launcher for Windows, in the spirit of Raycast: press a shortcut, type, hit Enter.
WinUI 3 on .NET 10, unpackaged, with the Windows App SDK bundled.

## What it does

- **Alt+Space** opens and closes it, centred on the monitor under the pointer. Esc, the shortcut again,
  or clicking anywhere else hides it. It has no taskbar button and no Alt+Tab entry.
- Lists every app in Start's **All apps**, desktop and Store apps alike (read from `shell:AppsFolder`),
  minus uninstallers and help files.
- Type to filter. Matching ranks exact, then prefix, then a word's prefix ("code"), every typed word
  ("studio code"), initials ("vsc", "ps" for PowerShell), substring, then letters in order ("ntpd").
  Apps you open often and recently rise; with nothing typed, they're listed first, then everything A–Z.
- **↑/↓** (or Ctrl+N/P, Ctrl+J/K) move, PgUp/PgDn jump, **Enter** opens, Esc clears and then hides.
- Built-in commands, found by typing: **Quit Launcher**, **Open Launcher Settings**,
  **Start Launcher with Windows** (On/Off).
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
  "Hotkey": "Alt+Space",
  "StartWithWindows": true
}
```

`Hotkey` takes modifiers (Alt, Ctrl, Shift, Win) and a key (A–Z, 0–9, F1–F24, Space, Enter, Tab, `` ` ``).
Quit and start it again after changing it. If the shortcut is taken (PowerToys Run also defaults to
Alt+Space), the launcher opens at start and says so in its footer.

## Layout

| File | What it does |
|---|---|
| `Program.cs` | Entry point; single instance; `--background` starts hidden |
| `App.xaml(.cs)` | Styles and theme brushes; starts the shortcut, the index and the window; crash log in `%LOCALAPPDATA%\Launcher` |
| `MainWindow.xaml(.cs)` | The window: borderless acrylic, show/hide/placement, search, results, keys, commands |
| `ResultItem.cs` | A row: name, icon or glyph, and its label on the right |
| `AppIndex.cs` | Reads Start's apps from `shell:AppsFolder` and opens them |
| `AppIcons.cs` | Each app's icon from the shell, cached on disk |
| `HotKey.cs` | The global shortcut (`RegisterHotKey` on its own thread) |
| `ShellThread.cs` | A single-threaded apartment for shell COM calls |
| `AcrylicBackdrop.cs` | Acrylic that's always drawn as active, so it never flashes solid |
| `StartWithWindows.cs` | The launcher's line in the registry's `Run` key |
| `Native.cs` | Win32 interop |
| `Core/` | UI-free logic, tested in `Launcher.Tests`: matching (`Matcher`), ranking (`Ranking`), usage (`UsageBook`), the shortcut (`Shortcut`), placement, settings, the cached app list, the startup command |
