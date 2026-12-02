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
  ("studio code"), initials ("vsc", "ps" for PowerShell), then substring. Below those come guesses at what was
  meant, ranked together by how far the name is from what was typed: letters in order ("ntpd" → Notepad), best
  when they're close together or start words, and a name typed with a letter wrong, an extra one or two swapped
  ("outlpok", "otulook" → Outlook; one typo from four letters typed, two from eight, the first letter right). So
  "teasm" lists Microsoft Teams above Intel® Graphics Command Center, whose t, e, a, s, m are scattered across
  three words. Typos are offered only when nothing is found as typed: "paint" finds Paint, not PowerPoint too.
  Apps you open often and recently rise; with nothing typed, they're listed first, then everything A–Z.
- With nothing typed, the list leads with your recent searches, as Windows Search's home does: the last three
  things you typed something and then picked (an app, file, folder, Settings page or place), newest first, each
  as its row in a search, so Enter opens it again. Commands and emails aren't kept; neither is what's gone since.
  An app among them isn't listed again below. The last 20 are kept in `%LOCALAPPDATA%\Launcher\recent.json`.
- Apps and commands are also found by other words, as Settings' pages are: "browser" finds every browser,
  "email" the mail apps, "spreadsheet" Excel, by the kinds Windows knows them as (Default apps' registrations,
  `Software\Clients`, matched to Start's apps by the program they run). Windows' own apps and the commands have
  words of their own (`AppWords`): "screenshot" finds Snipping Tool, "command line" Terminal, "power off" Shut
  down. A word is found from its start, as typed, a step below the same match on a name.
- **↑/↓** (or Ctrl+N/P, Ctrl+J/K) move, PgUp/PgDn jump, **Enter** opens, Esc clears and then hides. Hold
  **Ctrl** and the end of the search field says what Ctrl+Enter does to the selected row ("Show in folder" for a
  file, "New window" for a running app), as Spotlight does with ⌘. It shows once Ctrl has been held on its own for a quarter of a second, so
  a quick Ctrl+Enter or Ctrl+V never flashes it.
  Rows that appear under a resting mouse pointer don't light up as though pointed at; they take notice of the
  pointer once it moves (the wheel still scrolls them), as in Raycast and Spotlight.
- Apps with windows open are marked like on the taskbar, with a short grey line under the icon. **Enter** switches to a running app (to its last-used window, restored if
  minimized, on whichever virtual desktop); **Ctrl+Enter** starts a new one instead.
- The footer is Start's: your account picture (a menu headed by your name, email and organisation, then Account
  settings, Lock, Sign out), a ··· menu for the launcher (Launcher settings, Quit Launcher) and power (Sleep,
  Hibernate, Shut down, Restart; Sleep and Hibernate only while the PC supports them, checked each time it opens).
  Between them, a notice when something needs saying, such as the shortcut being taken.
- Something you picked that couldn't be opened is said on its row, where you'll see it: the row leads the list,
  selected, with a red mark on its icon, why under its name ("“report.docx” has been moved or deleted"), and
  "Try again ↵" on its right. If that happens within a few seconds of picking it, the launcher comes back to the
  search you picked it from, so a mistyped command is there to fix; later than that, it leads the empty list the
  next time the launcher opens. Typing something else, or closing the launcher, clears it.
- Built-in commands, found by typing: **Quit Launcher**, **Open Launcher settings**,
  **Start Launcher with Windows** (On/Off), and power: **Lock**, **Sleep**, **Hibernate** (each only where
  available) and **Shut down**, which asks first (Enter twice to shut down, Esc to back out).
- **Files and folders** by name, from the first letter typed, mixed with the apps by how well each name matches: a
  file that matches better ranks above an app, and an app wins a tie. One letter alone finds only names that start
  with it, since it's somewhere in most names.
  **Enter** opens one; **Ctrl+Enter** opens the folder it's in with it selected. Searched: your user folder,
  minus hidden folders, dot folders (`.git`) and folders named in `SkipFolders` (AppData, `node_modules`, build
  output). Files you open often rank higher, as apps do; files changed lately, a little. Each shows the icon
  File Explorer does: its type's, or its own for programs, shortcuts and customised folders like Downloads.
  Files OneDrive keeps online only are never read for an icon, since that would download them; they show
  their type's. Images and videos (as Windows perceives a type) show their thumbnail instead, with their type's
  icon as a badge, as Spotlight shows a file: from Windows' thumbnail cache within a moment, or made in the
  background and shown when ready (never for a file kept online only). Documents don't: at 28 pixels a page is a
  near-blank sheet that says less than its type's icon.
  Under its name, each says where it is, which tells three folders called `docs` apart. It reads nearest first:
  the folder it's in, a shade darker, then where that is ("autoclock in Code\at"). Paths start from your own
  folder; OneDrive and SharePoint sites are named ("Checklists in Quality"). A path too long for the row gives up
  its middle folders first, keeping where it starts and the part next to the folder ("Records in Facilities
  Global\…\Space Management"). Every row is the same height, with a second line or without.
- **Office's recent documents**, the ones in File › Open › Recent in Word, Excel and PowerPoint, including those
  only in SharePoint or OneDrive, which no folder on this PC has (Office keeps a shortcut to each in
  `%APPDATA%\Microsoft\Office\Recent`; a document turns up as soon as Office opens it). **Enter** opens one in its
  Office desktop app (an Office URI, `ms-excel:ofe|u|…`), or the browser for other types; **Ctrl+Enter** opens its
  SharePoint folder in the browser.
- **Microsoft 365's documents**, the ones Start's Recommended and File Explorer's Home list: those you opened, and
  those others edited or shared with you, in OneDrive, SharePoint or Loop, whether or not Office on this PC has
  opened them. They're read from Home, a shell folder, whose items carry their web address
  (`System.Home.WebUrl`), so they open as Office's recent documents do and a document in both lists shows once.
  Each is named by its title, without its type's extension, as Start and Office name it ("Kumasi Seating
  Arrangement"; its icon says it's a workbook). Under its name, it says where it is: in someone's OneDrive as
  Microsoft 365 names it ("Amos Kojo Dadzie's OneDrive"), on a SharePoint site by the site's title where Home gives
  it ("Facilities Global"; every site's default library, "Shared Documents", is left out), and in Loop as "Loop".
  On the right, as a caption, what happened to it ("Amos Kojo Dadzie edited this"). Home's files on this PC are
  left to the index. It's read at start and again on opening, at most every five minutes.
- **Settings and Control Panel**, as Start finds them, from two letters typed and mixed in by how well they match:
  - Settings' pages ("Display", "Bluetooth & devices"), also found by other words ("brightness", "wifi").
  - The settings on them, from three letters: the thousand or so Settings' own search knows ("Night light", "Turn on
    dark mode for apps"), named in your language. Each opens its page.
  - Control Panel's items and tasks ("Device Manager", "Edit the system environment variables"), with their icons.

  Settings' pages and settings show their icons as Start does, from Windows' own data. A page shows the icon its
  settings share, since Windows gives every setting on a page the page's icon. Some of these icons are in a font
  of the Settings app's own (`SettingsIcons.ttf`), which XAML won't load from where Windows keeps it. Those are
  drawn by GDI, which loads the font for the launcher alone, and are tinted in the text colour. Under its name, a
  page or setting says where in Settings it is (Night light: "Display in Settings\System"), as a file says its folder; Control Panel's items say
  "Control Panel" on the right, as apps say "Application".
- **File Explorer's places**, which are neither apps nor files on disk: This PC, Recycle Bin, Network, Home, Gallery,
  Libraries and Fonts (those this Windows has), named as File Explorer names them in your language. Found by name
  ("bin", "pc") or by the words people use ("trash", "my computer", "quick access"; below a match by name), and in
  another language by their English names too. They rank just below an app that matches as well, rise with use, and
  are in files mode too. Each shows File Explorer's icon with "File Explorer" on the right; **Enter** opens it there.
  The Recycle Bin's icon shows whether it's empty: it's read again whenever the bin changes (its folders on each drive
  are watched), never on opening, so it's right when the launcher appears.
- **Outlook's mail**, from three letters typed: the emails whose subject, sender or body has every word typed (each
  as the start of a word, as Outlook's search finds them), up to the 100 newest. It's classic Outlook's mail as
  Windows Search indexes it: Outlook keeps a copy of your mailbox on this PC and hands it to the index, so it's
  searched with no sign-in of the launcher's own (and no app registration), in tens of milliseconds, without
  asking Outlook. Each row is laid out as Spotlight lays out an email: Outlook's icon, who it's from in bold then
  the subject in bold grey, under them the start of its text, and on the
  right when it came, as you'd say it ("12 minutes ago", "Yesterday",
  "Wednesday", "12 November"). Emails rank below apps and files, by how many of the words typed are in the subject
  or sender, in any mix ("abena bonus" is Abena's email about the bonus; a recipient counts half, the body not at
  all), then the newest first; a flagged email ranks as if it came today, and a conversation shows once, as its best
  match. **Enter** opens one in its own window, as double-clicking it in Outlook does: its address in the index
  ends in its ID (`mapi16://…/Inbox/곯가가…`, a byte to a character from U+AC00), which Outlook opens through its
  automation (`GetItemFromID`), starting it if need be. New Outlook gives the index nothing, so its mail isn't
  found. All of it is in [docs/outlook-mail.md](docs/outlook-mail.md); see `SearchMail` below.
- When nothing matches, **a web search** for what you typed (Google by default; see `WebSearch` below).
- **Modes**, as Spotlight's filters: type a kind's name and a colon (`apps:`, `files:`, `mail:`, `settings:`; `app:`,
  `file:`, `email:` and `setting:` work too; and `run:`, below) and only that kind is searched, shown by a badge leading the field
  ("Mail") and said by the field ("Search mail"). Typing the start of a mode's name ("ma", "fr") offers it as a row
  just below the top one ("Search mail", with `mail:` on its right to teach the shortcut); typing its name ("search
  mail") puts it at the top. Enter goes into it. Each lists something before anything's typed: every app, most used
  first then A–Z; the documents you opened last; the newest emails; every Settings page, setting and Control Panel
  item, most used first then A–Z. Mail and settings are searched from one letter. There's no web search in a mode.
  **Backspace** in an empty field takes the badge off; **Escape** clears what's typed, then leaves the mode, then
  closes; closing the launcher leaves it too.
- **Mail by who it's from or to**, as Mail on the Mac filters it: type `from:` or `to:` (in any mode) and you type
  into a token ("From ab"), which lists the people on your mail to pick from: for `from:` those who sent it, for `to:`
  those it went to (Cc included), best match then most emails first, and an address typed in full. **Enter** picks
  one ("From Abena Mensah"), and only their emails are listed and searched. `from:` and `to:` chain, in either
  order, one of each: after "From Abena", `to:` lists whom her emails went to. You're among the people only once you
  type your name (`from:jude`, for what you sent). **Backspace** in an empty field takes off the last token, then the
  mode. See [docs/outlook-mail.md](docs/outlook-mail.md).
- **Run**, in place of Windows' Run box: **Win+R** opens the launcher in Run (or type `run:`, or "run" and Enter),
  and **Enter** runs what's typed as Run does: a program on the PATH or in App Paths, with arguments (`cmd /k dir`,
  `excel`), a path or a folder in your home (`%temp%`, `\\server\share`, `Desktop`), an address (`shell:startup`,
  `ms-settings:display`, `https://…`). Environment variables are expanded and it starts in your home folder, as in
  Run. **Ctrl+Enter** (or Run's **Ctrl+Shift+Enter**) runs it as administrator. With nothing typed, Run lists the
  commands run lately, and as you type, those that start with it; the list is Windows' own (`RunMRU`), so Run in the
  launcher and Windows' Run box share it. In everyday search, what's clearly a command (a path, an address,
  `services.msc`) gets a row to run it, first; a program's name, on its own or with arguments (`regedit`,
  `cmd /k dir`), gets one only if nothing's found as typed, since it may start an app's name instead ("Store
  Microsoft" is the Microsoft Store, though `store` is its alias). **Escape** closes Run when Win+R opened it. One that isn't
  found comes back on its row ("Couldn't find “mstcs”. Check the name and try again."). See `TakeOverWinR` below.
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
- Settings search is in memory too, and takes about a millisecond. Settings' pages are listed in `SettingsPages`
  by their `ms-settings:` addresses, the documented way to open one. The settings on them come from the data
  Settings' own search reads (`%WINDIR%\ImmersiveControlPanel\Settings\AllSystemSettings_{…}.xml`), whose names
  and keywords are resource references. Windows takes several seconds to read those in your language
  (`SHLoadIndirectString`), so they're kept on disk (`windows-settings.json`). They're read again only when
  Windows updates the file or your language changes. The file isn't documented: if it changes or goes, the pages
  remain. Control Panel is read from the shell (All Control Panel Items, All Tasks), which lists only what applies to
  this PC. Each item is opened by its ID list from that read, since the shell can't parse its tasks' paths back.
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
  "TakeOverWinR": true,
  "StartWithWindows": true,
  "FileSearch": {
    "Enabled": true,
    "Folders": [ "%USERPROFILE%" ],
    "SkipFolders": [ "AppData", "node_modules", "bin", "obj", "packages", "__pycache__", "venv", "target", "dist", "build" ]
  },
  "SearchMail": true,
  "WebSearch": "https://www.google.com/search?q=%s"
}
```

`SearchMail` turns Outlook's mail in the results on or off. It needs classic Outlook with your mailbox kept on this
PC (Cached Exchange Mode, its default) and Windows Search on. Without classic Outlook there's simply no mail; with
Windows Search not answering, the launcher says so (in mail mode in place of the results, otherwise in the footer)
rather than showing "No results", and the footer says "Searching mail…" while a mail search takes longer than
300ms.

`WebSearch` is the search page offered when nothing matches: its address, with `%s` where the words go
(`https://duckduckgo.com/?q=%s`, `https://www.bing.com/search?q=%s`). Leave it empty to turn it off.

`Hotkey` is `Win` for the Windows key on its own, or modifiers (Alt, Ctrl, Shift, Win) and a key (A–Z, 0–9,
F1–F24, Space, Enter, Tab, `` ` ``), such as `Alt+Space`. Quit and start it again after changing it. If the
shortcut is taken (PowerToys Run defaults to Alt+Space), the launcher opens at start and says so in its footer.

`TakeOverWinR` has Win+R open the launcher's Run in place of Windows' Run box; `false` leaves Win+R to Windows.
It works through the same keyboard hook as `Win` (below), whatever the `Hotkey`: R is kept from Windows and the
unassigned key sent in its place, so letting go of Win doesn't open Start. While an app running as administrator is
in front, Windows' Run box opens as usual. Quit and start the launcher again after changing it.

`Win` works through a low-level keyboard hook, since `RegisterHotKey` can't take a key on its own: a tap of the
key (down and up with nothing pressed in between) opens the launcher, and an unassigned key (0xE8) is sent
before the key comes up so Windows doesn't open Start too. While an app running as administrator is in front,
Windows doesn't let the launcher send that key, so Start opens as usual.

## Layout

| File | What it does |
|---|---|
| `Program.cs` | Entry point; single instance; `--background` starts hidden |
| `App.xaml(.cs)` | Styles and theme brushes (outlines in a contrast theme; Segoe UI Variable Display throughout); starts the shortcut, the indexes and the window; crash log in `%LOCALAPPDATA%\Launcher` |
| `MainWindow.xaml(.cs)` | The window: borderless acrylic, show/hide/placement, search, results, keys, commands |
| `ResultItem.cs` | A row: name, icon or glyph, where it is (under the name) or what it is (on the right) || `AppIndex.cs` | Reads Start's apps from `shell:AppsFolder` (with the program each shortcut starts) and opens them |
| `Account.cs` | Your name, email and picture (`Windows.System.User`), and organisation (the PC's Entra join, `NetGetAadJoinInformation`) |
| `AccountHeader.cs` | The top of the account menu: a disabled menu item templated (in `App.xaml`) as picture, name, email, organisation |
| `Power.cs` | Lock, sign out, sleep, hibernate, shut down and restart |
| `QueryBox.xaml(.cs)` | The search field. Its text is a TextBlock, because TextBox can't draw Segoe UI Variable Display (its edit engine falls back to Segoe UI); typing, caret, selection, clipboard, undo and the right-click menu are done here as TextBox does them |
| `RunningApps.cs` | Tracks which apps have windows open, as the taskbar does, and switches to them |
| `AppKinds.cs` | Reads the kinds of app Windows knows programs as (Default apps' registrations, `Software\Clients`): which are browsers, mail apps, spreadsheets…, for `AppWords` |
| `VirtualDesktops.cs` | Windows' `IVirtualDesktopManager`: brings the launcher to your desktop, finds windows on others |
| `FileSearch.cs` | File search: the crawl, the change watchers, the cache, opening and revealing files |
| `ExplorerHome.cs` | Microsoft 365's documents, read from File Explorer's Home, with where each is and what happened to it |
| `MailSearch.cs` | Outlook's mail: searches Windows Search's index (OLE DB, one connection on a thread of its own) and opens an email through Outlook's automation |
| `LocationText.cs` | A row's second line, nearest folder first; a long path gives up its middle before its end |
| `HighlightText.cs` | Sets a TextBlock's text with the words typed highlighted in yellow, as Outlook's search does (an email's sender, subject and preview) |
| `WindowsSettings.cs` | Settings and Control Panel: reads Settings' search data in your language and Control Panel from the shell, and opens them |
| `ShellIcons.cs` | Reads icons from the shell (from a path, or a file kind's without a file) and caches them on disk |
| `GlyphIcons.cs` | Draws glyphs from an icon font that isn't installed (the Settings app's own) for the rows to show |
| `AppIcons.cs` | Apps' icons, as Start shows them, and Control Panel's |
| `FileIcons.cs` | Files' icons, prepared from the index ahead of searches; one read again past the caches when it changes (`Reload`) |
| `ShellPlaces.cs` | File Explorer's places this PC has, named as the shell names them in your language |
| `RecycleBinWatcher.cs` | Says when the Recycle Bin changes (its folders watched, a burst said once), for its icon |
| `FileThumbnails.cs` | Images' and videos' thumbnails, from Windows' thumbnail cache or made in the background |
| `HotKey.cs` | The global shortcut, on its own thread: `RegisterHotKey`, or a keyboard hook for the Windows key on its own; the hook takes Win+R too |
| `RunBox.cs` | Run: finds commands on the PATH (each folder's names read once a minute), in App Paths and among protocols, runs them, and reads and adds to Run's list (`RunMRU`) |
| `ShellThread.cs` | A single-threaded apartment for shell COM calls |
| `AcrylicBackdrop.cs` | Acrylic that's always drawn as active, so it never flashes solid |
| `StartWithWindows.cs` | The launcher's line in the registry's `Run` key |
| `Native.cs` | Win32 helpers: taking the foreground, topmost, cloaking, sending keys |
| `NativeMethods.txt` | The Windows APIs used; [CsWin32](https://github.com/microsoft/CsWin32) generates their declarations at build time (`Windows.Win32.PInvoke`), so none are written by hand |
| `Core/` | UI-free logic, tested in `Launcher.Tests`: matching (`Matcher`, and `FileMatch` for file names) and the other words apps and commands are found by (`AppWords`), the file index (`FileIndex`), what it covers (`FileScope`) and which icon a file shares (`FileIconKey`), where a file is (`FileLocation`), Office's recent documents (`OfficeRecent`), Outlook's mail in the index (`OutlookMail`) and the people on it (`OutlookPeople`), search modes and mail's filters (`SearchMode`, `SearchState`), ordering rows that arrive after the list was drawn
(`LateRows`), what the list and footer say (`ResultsStatus`), what to say when something can't be opened,
and where (`LaunchFailure`, `FailedLaunch`), where the search field's caret can go (`TextStops`), what to set apart for the words typed (`Highlighted`), Settings' pages and search (`SettingsPages`, `SettingsCatalog`), File Explorer's places (`SystemPlaces`) and where the Recycle Bin keeps its files (`RecycleBin`), the web search (`WebSearch`), which app a window belongs to (`AppWindowMatcher`), ranking (`Ranking`), usage (`UsageBook`), Run's commands and list (`RunTargets`, `RunHistory`), the shortcut (`Shortcut`, `WinKeyTap`), placement, settings, the cached app list, the startup command |
