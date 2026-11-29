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
- **Files and folders** by name, from two letters typed, mixed with the apps by how well each name matches: a
  file that matches better ranks above an app, and an app wins a tie.
  **Enter** opens one; **Ctrl+Enter** opens the folder it's in with it selected. Searched: your user folder,
  minus hidden folders, dot folders (`.git`) and folders named in `SkipFolders` (AppData, `node_modules`, build
  output). Files you open often rank higher, as apps do; files changed lately, a little. Each shows the icon
  File Explorer does: its type's, or its own for programs, shortcuts and customised folders like Downloads.
  Files OneDrive keeps online only are never read for an icon, since that would download them; they show
  their type's.
- **Office's recent documents**, the ones in File › Open › Recent in Word, Excel and PowerPoint, including those
  only in SharePoint or OneDrive, which no folder on this PC has (Office keeps a shortcut to each in
  `%APPDATA%\Microsoft\Office\Recent`; a document turns up as soon as Office opens it). **Enter** opens one in its
  Office desktop app (an Office URI, `ms-excel:ofe|u|…`), or the browser for other types; **Ctrl+Enter** opens its
  SharePoint folder in the browser.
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
- File icons are ready before they're searched for, so a row has its icon from the start. When the index loads,
  every kind of file in it gets its icon read into memory (one per type, and one for folders): from the cache, or
  from the shell by a made-up "simple" item, a name and attributes in a bind context that the shell takes
  instead of asking the disk, so no file is touched (the technique is in Raymond Chen's "Creating a simple pidl").
  Icons of their own (programs, shortcuts, customised folders) are read into the cache, newest first. A search
  waits up to 250ms for any its results still lack, which is only a type that appeared since.
- File search never touches the disk: every name is in memory, lowercased end to end in one buffer that a search
  scans with one vectorised `IndexOf`, scoring only the names it lands in, and only those that could make the
  list. Typing more narrows the last search's matches instead of starting over. It runs off the UI thread, and a
  newer keystroke cancels an older search. Measured on 233,000 real file names: 1–5 ms for most queries, about
  20 ms for two letters; the 7,000 in a typical user folder take well under 1 ms.
- The file index is cached on disk (`files.bin`) and read afresh from the folders in the background at start (and
  hourly), at background I/O priority. In between, changes come from Windows as they happen
  (`ReadDirectoryChangesW`, through `FileSystemWatcher`): each folder in a searched folder is watched separately,
  so busy folders that are left out (AppData) never flood it, and if Windows reports that changes were lost,
  the folders are read again.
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
  "StartWithWindows": true,
  "FileSearch": {
    "Enabled": true,
    "Folders": [ "%USERPROFILE%" ],
    "SkipFolders": [ "AppData", "node_modules", "bin", "obj", "packages", "__pycache__", "venv", "target", "dist", "build" ]
  }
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
| `FileSearch.cs` | File search: the crawl, the change watchers, the cache, opening and revealing files |
| `ShellIcons.cs` | Reads icons from the shell (from a path, or a file kind's without a file) and caches them on disk |
| `AppIcons.cs` | Apps' icons, as Start shows them |
| `FileIcons.cs` | Files' icons, prepared from the index ahead of searches |
| `HotKey.cs` | The global shortcut, on its own thread: `RegisterHotKey`, or a keyboard hook for the Windows key on its own |
| `ShellThread.cs` | A single-threaded apartment for shell COM calls |
| `AcrylicBackdrop.cs` | Acrylic that's always drawn as active, so it never flashes solid |
| `StartWithWindows.cs` | The launcher's line in the registry's `Run` key |
| `Native.cs` | Win32 helpers: taking the foreground, topmost, cloaking, sending keys |
| `NativeMethods.txt` | The Windows APIs used; [CsWin32](https://github.com/microsoft/CsWin32) generates their declarations at build time (`Windows.Win32.PInvoke`), so none are written by hand |
| `Core/` | UI-free logic, tested in `Launcher.Tests`: matching (`Matcher`, and `FileMatch` for file names), the file index (`FileIndex`), what it covers (`FileScope`) and which icon a file shares (`FileIconKey`), Office's recent documents (`OfficeRecent`), which app a window belongs to (`AppWindowMatcher`), ranking (`Ranking`), usage (`UsageBook`), the shortcut (`Shortcut`, `WinKeyTap`), placement, settings, the cached app list, the startup command |
