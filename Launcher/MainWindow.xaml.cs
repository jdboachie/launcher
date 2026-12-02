using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace Launcher;

public sealed partial class MainWindow : Window
{
    private const int WidthDips = 680;
    private const int HeightDips = 476;
    private const int PageRows = 6;

    /// <summary>
    /// Settings are searched from this many letters typed: one would list ten of Settings' pages above everything
    /// else. Files are searched from the first (one letter finds only names that start with it, see <see cref="FileMatch"/>).
    /// </summary>
    private const int SettingsQueryMinLength = 2;

    /// <summary>At most this many files in the results.</summary>
    private const int MaxFiles = 20;

    /// <summary>
    /// At most this many emails in the results, the newest that match. They rank below apps and files, so they don't
    /// crowd them out; a short word is in thousands, and past this many you'd search in Outlook.
    /// </summary>
    private const int MaxMail = 100;

    /// <summary>At most this many Settings pages, settings and Control Panel items in the results.</summary>
    private const int MaxSettings = 10;

    /// <summary>
    /// How long the results wait for files before showing without them. Files nearly always come in well under
    /// this, and the list is drawn once, with them; on a very large index the apps show first and files follow.
    /// </summary>
    private static readonly TimeSpan FileWait = TimeSpan.FromMilliseconds(30);

    /// <summary>
    /// How long Ctrl is held on its own before the selected row says what Ctrl+Enter does, as Spotlight does with ⌘.
    /// Ctrl used as a modifier (Ctrl+Enter, Ctrl+V) is let go or joined by its key well within this, so it never shows.
    /// </summary>
    private static readonly TimeSpan CtrlHold = TimeSpan.FromMilliseconds(250);

    /// <summary>The account picture's largest size: 40 in the account menu (the footer's is 32).</summary>
    private const int PictureDips = 40;

    private const string QuitId = "launcher:quit";
    private const string StartupId = "launcher:startup";
    private const string SettingsId = "launcher:settings";
    private const string LockId = "power:lock";
    private const string SleepId = "power:sleep";
    private const string HibernateId = "power:hibernate";
    private const string ShutDownId = "power:shutdown";
    private const string WebSearchId = "web:search";
    private const string ModePrefix = "mode:";
    private const string RunPrefix = "run:";

    /// <summary>Run's glyph: a command prompt, for a command, and on Run's badge, until Run's own icon is read.</summary>
    private const string RunGlyph = "\uE756";

    /// <summary>Windows' Run box's own icon, once read: on Run's badge, its offer, and commands without a program's icon.</summary>
    private static ImageSource? _runIcon;

    private readonly HWND _hwnd;
    private readonly Dictionary<string, ResultItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AppEntry> _entries = [];

    /// <summary>Other words the apps and commands are found by ("browser", "screenshot"), by ID: see <see cref="AppWords"/>.</summary>
    private Dictionary<string, string[]> _words = new();
    private readonly ResultItem _startupCommand;
    private readonly Dictionary<string, (ResultItem Row, SettingEntry Entry)> _settingRows = new(StringComparer.OrdinalIgnoreCase);
    private SettingsSearch? _settings;
    private readonly Dictionary<string, FontFamily> _glyphFonts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<SettingIcon, Task<byte[]?>> _glyphMasks = [];
    private readonly Dictionary<SettingIcon, ImageSource> _glyphImages = [];
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();
    private HashSet<string> _appNames = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly RunningApps _runningApps;
    private RunningSnapshot _running = RunningSnapshot.None;
    private CancellationTokenSource? _search;
    private bool _quitting;
    private bool _open;
    private bool _rendered;
    private HWND _previous;
    private string _notice = "";
    private ContentDialog? _dialog;
    private bool _canSleep;
    private bool _canHibernate;
    private readonly DispatcherQueueTimer _ctrlTimer;
    private bool _ctrlHeld;

    /// <summary>
    /// How long a search runs before the footer says it's searching: a quick one finishes unannounced, so the notice
    /// doesn't flash on every keystroke.
    /// </summary>
    private static readonly TimeSpan BusyAfter = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherQueueTimer _busyTimer;

    /// <summary>What's being waited on, said in the footer once <see cref="BusyAfter"/> has passed ("Searching mail…").</summary>
    private string? _busy;
    private string? _busyPending;

    /// <summary>Why the last search couldn't be done (Windows Search not answering), until the next one.</summary>
    private string? _searchFailure;

    /// <summary>
    /// What you picked that couldn't be opened, and its row, which leads the list marked with why while the search
    /// stays as it is (see <see cref="FailedLaunch"/>); until the launcher next closes.
    /// </summary>
    private (FailedLaunch Failure, ResultItem Row)? _failed;

    /// <summary>The search the last pick was made in, to come back to if it fails.</summary>
    private (SearchState State, string Query) _pickedFrom = (SearchState.Everything, "");

    /// <summary>The modes and filters offered as rows ("Search mail"), by id.</summary>
    private readonly Dictionary<string, (SearchMode Mode, MailRole? Role, ResultItem Row)> _modeRows = new(StringComparer.OrdinalIgnoreCase);

    public MainWindow()
    {
        InitializeComponent();
        Title = "Launcher";
        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(AppWindow.Id);

        SystemBackdrop = new AcrylicBackdrop();
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;
        Native.HideFromTaskbar(_hwnd);
        Native.RoundCorners(_hwnd);
        Native.DisableTransitions(_hwnd);

        _ctrlTimer = DispatcherQueue.CreateTimer();
        _ctrlTimer.Interval = CtrlHold;
        _ctrlTimer.IsRepeating = false;
        _ctrlTimer.Tick += (_, _) =>
        {
            _ctrlHeld = true;
            UpdateCtrlAction();
        };
        _busyTimer = DispatcherQueue.CreateTimer();
        _busyTimer.Interval = BusyAfter;
        _busyTimer.IsRepeating = false;
        _busyTimer.Tick += (_, _) =>
        {
            _busy = _busyPending;
            UpdateFooter();
        };
        Root.PreviewKeyDown += Root_PreviewKeyDown;
        Root.PreviewKeyUp += Root_PreviewKeyUp;
        Root.PointerMoved += Root_PointerMoved;
        Root.PointerPressed += (_, _) => Results.IsHitTestVisible = true;
        Root.PointerWheelChanged += Root_PointerWheelChanged;

        AppWindow.Closing += (_, e) =>
        {
            if (_quitting) return;
            e.Cancel = true;
            HideLauncher();
        };
        Activated += (_, e) =>
        {
            var active = e.WindowActivationState != WindowActivationState.Deactivated;
            Query.WindowActivated(active);
            if (!active)
            {
                // Something else was clicked and has the focus already; just get out of the way.
                HideLauncher(returnFocus: false);
            }
            else
            {
                // Also here, not only in ShowLauncher: on the very first open the box isn't loaded yet when that runs.
                Query.Focus(FocusState.Programmatic);
            }
        };
        Query.TextChanged += (_, _) =>
        {
            // A mode's name and a colon ("mail:") puts the search in that mode; what follows is the search. Not in
            // Run, where it's part of a command ("file:///C:/notes.txt").
            if (_state.Mode != SearchMode.Run && SearchModes.Parse(Query.Text) is { } typed && CanEnter(typed.Mode))
            {
                // In mail, "from:" or "to:" adds to the filters there are, in any order; one of each, the newer
                // taking the place of the older.
                Show(_state.Enter(typed.Mode, typed.Role), typed.Text);
            }
            else Refresh();
        };
        Query.MenuClosed += Flyout_Closed;

        AddCommand(new AppEntry(QuitId, "Quit Launcher", EntryKind.Command), "");
        AddCommand(new AppEntry(SettingsId, "Open Launcher settings", EntryKind.Command), "");
        _startupCommand = AddCommand(new AppEntry(StartupId, "Start Launcher with Windows", EntryKind.Command), "");
        UpdateStartupCommand();
        // Power commands, like Start's power menu; sleep and hibernate show only while the PC supports them.
        AddCommand(new AppEntry(LockId, "Lock", EntryKind.Command), "");
        AddCommand(new AppEntry(SleepId, "Sleep", EntryKind.Command), "");
        AddCommand(new AppEntry(HibernateId, "Hibernate", EntryKind.Command), "");
        AddCommand(new AppEntry(ShutDownId, "Shut down", EntryKind.Command), "");
        // The modes, offered when what's typed starts one's name (not ranked with the commands: "se" would list
        // every "Search …"); each shows its shortcut on the right, to teach it.
        foreach (var (mode, role, name) in SearchModes.Offered)
        {
            var shortcut = SearchModes.Shortcut(mode, role);
            var id = ModePrefix + shortcut;
            _modeRows[id] = (mode, role, new ResultItem(new AppEntry(id, name, EntryKind.Command), ModeGlyphOf(mode), shortcut));
        }
        UpdatePowerOptions();
        Refresh();
        AppIcons.LoadResource(RunBox.IconLocation, icon =>
        {
            _runIcon = icon;
            _modeRows[ModePrefix + SearchModes.Shortcut(SearchMode.Run, null)].Row.Icon = icon;
            ShowModeIcon();
        });
        _runningApps = new RunningApps(snapshot => DispatcherQueue.TryEnqueue(() =>
        {
            _running = snapshot;
            if (_open) UpdateRunning();
        }));
        _ = LoadAccount();
        _ = LoadPlaces();
        Root.ActualThemeChanged += (_, _) => RetintGlyphs();
        // Raised (off this thread) when the theme or a contrast theme changes; in a desktop app, it's the event that can be.
        _uiSettings.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(RetintGlyphs);
        // Menus get desktop acrylic of their own, as Start's do; in-window acrylic would have only this
        // window's transparent background to blur. A backdrop needs the menu in its own popup window.
        foreach (var flyout in Menus) flyout.SystemBackdrop = new AcrylicBackdrop();
        // Focusing activates the window, so only when it's opening, never while it warms up out of sight.
        Root.Loaded += (_, _) =>
        {
            if (_open) Query.Focus(FocusState.Programmatic);
        };
    }

    /// <summary>Shown in the footer while there's nothing more pressing, such as the hotkey being taken.</summary>
    public string Notice
    {
        get => _notice;
        set
        {
            _notice = value;
            UpdateFooter();
        }
    }

    public void Toggle()
    {
        if (_open) HideLauncher();
        else ShowLauncher();
    }

    /// <summary>Whether the launcher was opened for Run (Win+R): then Escape closes it from Run, as it does Windows' Run box.</summary>
    private bool _openedForRun;

    /// <summary>
    /// Opens the launcher in Run, in place of Windows' Run box (Win+R). Put in Run first, and shown once that's drawn,
    /// so it opens in Run rather than on the everyday list that was drawn while it was closed.
    /// </summary>
    public void ShowRun()
    {
        var changed = _state.Mode != SearchMode.Run;
        if (!_open) _openedForRun = true;
        if (changed) Show(SearchState.Everything.Enter(SearchMode.Run, null), "");
        ShowLauncher(redrawn: changed);
    }

    /// <summary>
    /// Puts the launcher in front, centred on the monitor under the pointer. Between opens the window stays shown
    /// but cloaked (see <see cref="Native.Cloak"/>), so its content is already rendered and appears with it; with
    /// <paramref name="redrawn"/> (what it shows changed just now), it appears once that's drawn.
    /// </summary>
    public void ShowLauncher() => ShowLauncher(redrawn: false);

    private void ShowLauncher(bool redrawn)
    {
        var foreground = PInvoke.GetForegroundWindow();
        if (foreground != _hwnd) _previous = foreground;
        if (_open)
        {
            Native.BringToFront(_hwnd);
            Native.PutOnTop(_hwnd);
            return;
        }

        var scale = Native.ScaleAtCursor(out var cursor);
        var work = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).WorkArea;
        var place = Placement.Place(new Box(work.X, work.Y, work.Width, work.Height), Px(WidthDips), Px(HeightDips));
        var rect = new RectInt32(place.X, place.Y, place.Width, place.Height);

        // Left on another virtual desktop, the shell keeps it cloaked there; failing a move, a real hide and show brings it here.
        if (AppWindow.IsVisible && !VirtualDesktops.BringTo(_hwnd, foreground)) HideWindow();

        _open = true;
        Native.Cloak(_hwnd, true);
        AppWindow.MoveAndResize(rect);
        if (!AppWindow.IsVisible) AppWindow.Show(activateWindow: true);
        // Moving onto a monitor with another scale can resize the window once it's shown; put it back.
        if (AppWindow.Size.Width != rect.Width || AppWindow.Size.Height != rect.Height) AppWindow.MoveAndResize(rect);
        Native.BringToFront(_hwnd);
        // Above everything, picture in picture included; Windows only grants that to the foreground window.
        Native.PutOnTop(_hwnd);
        Query.Focus(FocusState.Programmatic);

        // Opening always starts from an empty search (no commands listed), so this only needs to be current by the first keystroke.
        UpdatePowerOptions();

        // Changed running marks need a frame drawn before they show, like a window that hasn't rendered yet.
        var marksChanged = UpdateRunning();
        if (_rendered && !marksChanged && !redrawn) Native.Cloak(_hwnd, false);
        else UncloakOnceRendered();
        App.RefreshAppsIfStale();
        App.RefreshSettingsIfStale();
        App.Files?.RefreshIfStale();

        int Px(int dips) => (int)Math.Round(dips * scale);
    }

    /// <summary>
    /// Shows the window cloaked, so XAML lays out and renders everything before the first open, which is then
    /// as instant as every other. Used when started in the background, as at sign-in.
    /// </summary>
    public void WarmUp()
    {
        Native.Cloak(_hwnd, true);
        AppWindow.Show(activateWindow: false);
        UncloakOnceRendered();
    }

    /// <summary>
    /// Hides the launcher by cloaking it. With <paramref name="returnFocus"/>, the window you were in before it
    /// opened gets the focus back (an invisible window mustn't keep it).
    /// </summary>
    public void HideLauncher(bool returnFocus = true)
    {
        if (!_open) return;
        _open = false;
        _openedForRun = false;
        EndCtrlHold();
        // Said while you were here; the next open starts clean.
        ClearFailure();
        Native.Cloak(_hwnd, true);
        foreach (var flyout in Menus) flyout.Hide();
        Query.CloseMenu();
        _dialog?.Hide();
        if (returnFocus) ReturnFocus();

        // Start fresh next time; done now, while cloaked (still rendering), so the next open shows it finished.
        if (_state.Mode != SearchMode.All) Show(SearchState.Everything, "");
        else if (Query.Text.Length > 0) Query.Text = "";
        else Refresh();
    }

    private void ReturnFocus()
    {
        if (PInvoke.GetForegroundWindow() == _hwnd && !(PInvoke.IsWindow(_previous) && PInvoke.SetForegroundWindow(_previous)))
        {
            // Nothing to hand the focus to; a real hide lets Windows pick the next window.
            HideWindow();
        }
    }

    /// <summary>A real hide: XAML stops rendering, so the next open waits for a fresh frame before uncloaking.</summary>
    private void HideWindow()
    {
        _rendered = false;
        AppWindow.Hide();
    }

    /// <summary>
    /// Uncloaks (if the launcher is meant to be open) once the content has loaded and drawn a frame
    /// (CompositionTarget.Rendered follows a frame; Rendering comes before one) and DWM has presented it (DwmFlush).
    /// Only for a window that hasn't been rendered yet: between opens it stays rendered, and uncloaks at once.
    /// </summary>
    private void UncloakOnceRendered()
    {
        // Handling Rendering keeps frames coming until we're done, even with nothing changing on screen.
        CompositionTarget.Rendering += KeepRendering;
        CompositionTarget.Rendered += OnRendered;

        void KeepRendering(object? sender, object e)
        {
        }

        void OnRendered(object? sender, RenderedEventArgs e)
        {
            if (!Root.IsLoaded) return;
            CompositionTarget.Rendering -= KeepRendering;
            CompositionTarget.Rendered -= OnRendered;
            _rendered = AppWindow.IsVisible;
            PInvoke.DwmFlush();
            if (_open) Native.Cloak(_hwnd, false);
        }
    }

    public void Quit()
    {
        _quitting = true;
        _runningApps.Dispose();
        _recycleBin?.Dispose();
        Close();
    }

    /// <summary>Takes a fresh read of the Start menu's apps, keeping the rows (and icons) of apps already known.</summary>
    public void SetApps(IReadOnlyList<AppEntry> apps)
    {
        var commands = _entries.Where(e => e.Kind == EntryKind.Command).ToList();
        var keep = new HashSet<string>(commands.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
        var added = new List<ResultItem>();

        _entries.Clear();
        foreach (var app in apps)
        {
            keep.Add(app.Id);
            _entries.Add(app);
            if (_items.TryGetValue(app.Id, out var item))
            {
                item.Update(app);
            }
            else
            {
                item = new ResultItem(app);
                _items[app.Id] = item;
                added.Add(item);
            }
        }
        _entries.AddRange(commands);
        _words = AppWords.For(_entries, AppKinds.Read());
        _appNames = new HashSet<string>(apps.Select(a => a.Name), StringComparer.CurrentCultureIgnoreCase);
        foreach (var gone in _items.Keys.Where(id => !keep.Contains(id)).ToList()) _items.Remove(gone);
        _runningApps.SetApps(new AppWindowMatcher(_entries));

        Refresh();

        // Icons load in the order the empty search lists them, so the first rows fill first.
        var order = Ranking.Rank("", _entries, App.Usage, DateTime.Now);
        var position = order.Select((e, i) => (e.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.OrdinalIgnoreCase);
        foreach (var item in added.OrderBy(i => position.GetValueOrDefault(i.Id, int.MaxValue))) AppIcons.Fill(item);
    }

    /// <summary>
    /// Takes a fresh read of Settings and Control Panel, keeping the rows (and icons) of what's already known. Settings'
    /// pages and settings show their glyphs, as Start does (the gear where Windows has none); Control Panel's items
    /// and tasks, their icons.
    /// </summary>
    public void SetSettings(IReadOnlyList<SettingEntry> entries)
    {
        var rows = new Dictionary<string, (ResultItem Row, SettingEntry Entry)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (rows.ContainsKey(entry.Id)) continue;
            if (!_settingRows.TryGetValue(entry.Id, out var known) || known.Entry.Name != entry.Name || known.Entry.Detail != entry.Detail
                || known.Entry.Icon != entry.Icon)
            {
                var installed = entry.Icon is { } icon && !IsInFontFile(icon) ? icon : null;
                // Settings' pages and settings say where they are under their names, as files do; Control Panel's
                // items say what they are on the right, as apps do.
                var inSettings = entry.Kind != SettingKind.ControlPanel;
                var row = new ResultItem(new AppEntry(entry.Id, entry.Name, EntryKind.Setting), installed?.Glyph ?? SettingsGlyph,
                    inSettings ? "" : entry.Detail, installed is null ? null : GlyphFont(installed.Font))
                {
                    // "Display in Settings"; a page at Settings' top is just "Settings".
                    Location = !inSettings ? null
                        : new FileLocation(entry.Detail.Length > 0 ? $"Settings\\{entry.Detail}" : "Settings"),
                };
                if (entry.Kind == SettingKind.ControlPanel) AppIcons.FillCached(row);
                else if (entry.Icon is { } drawn && IsInFontFile(drawn)) FillGlyph(row, drawn);
                known = (row, entry);
            }
            rows[entry.Id] = (known.Row, entry);
        }
        _settingRows.Clear();
        foreach (var (id, row) in rows) _settingRows[id] = row;
        _settings = new SettingsSearch(entries);
        Refresh();
    }

    /// <summary>An installed icon font, by name, made once.</summary>
    private FontFamily GlyphFont(string font)
    {
        if (!_glyphFonts.TryGetValue(font, out var family)) _glyphFonts[font] = family = new FontFamily(font);
        return family;
    }

    /// <summary>Whether the glyph is in a font file that isn't installed ("path#family"), which XAML can't draw.</summary>
    private static bool IsInFontFile(SettingIcon icon) => icon.Font.Contains('#');

    /// <summary>Shows a glyph from a font file, drawn by <see cref="GlyphIcons"/>; the gear shows until it's drawn, or if it can't be.</summary>
    private async void FillGlyph(ResultItem row, SettingIcon icon)
    {
        if (!_glyphMasks.TryGetValue(icon, out var drawing)) _glyphMasks[icon] = drawing = GlyphIcons.Render(icon.Font, icon.Glyph);
        try
        {
            await drawing;
            if (GlyphImage(icon) is { } image) row.Icon = image;
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    }

    /// <summary>A drawn glyph in the text colour, one image for every row that shows it; null until it's drawn.</summary>
    private ImageSource? GlyphImage(SettingIcon icon)
    {
        if (_glyphImages.TryGetValue(icon, out var image)) return image;
        if (!_glyphMasks.TryGetValue(icon, out var drawing) || !drawing.IsCompletedSuccessfully || drawing.Result is not { } mask) return null;
        return _glyphImages[icon] = AppIcons.ToBitmap(GlyphIcons.Tint(mask, GlyphColor()));
    }

    /// <summary>
    /// The colour drawn glyphs are in, as the rows' text and other glyphs are (TextFillColorPrimary), or a contrast
    /// theme's text colour.
    /// </summary>
    private Windows.UI.Color GlyphColor() =>
        Native.IsHighContrast ? _uiSettings.UIElementColor(Windows.UI.ViewManagement.UIElementType.WindowText)
        : Root.ActualTheme == ElementTheme.Dark ? Colors.White
        : Windows.UI.Color.FromArgb(0xE4, 0, 0, 0);

    /// <summary>Draws the glyphs again in the new text colour, after the theme or contrast setting changes.</summary>
    private void RetintGlyphs()
    {
        _glyphImages.Clear();
        foreach (var (row, entry) in _settingRows.Values)
            if (entry.Icon is { } icon && IsInFontFile(icon) && GlyphImage(icon) is { } image) row.Icon = image;
    }

    /// <summary>
    /// Settings' pages and settings and Control Panel's items that match, scored on the apps' scale. A Control Panel
    /// item that's also in Start (Windows Tools) shows once, as the app.
    /// </summary>
    private IEnumerable<(ResultItem Row, double Score)> SearchSettings(string query, int minLength = SettingsQueryMinLength, int max = MaxSettings,
        int settingMinLength = SettingsSearch.SettingMinLength)
    {
        if (_settings is null || query.Trim().Length < minLength) return [];
        var now = DateTime.Now;
        return _settings.Search(query, max, id => App.Usage.Bonus(id, now), settingMinLength)
            .Where(h => !(h.Entry.Kind == SettingKind.ControlPanel && _appNames.Contains(h.Entry.Name)))
            .Where(h => _settingRows.ContainsKey(h.Entry.Id))
            .Select(h => (_settingRows[h.Entry.Id].Row, h.Score));
    }

    /// <summary>Every Settings page, setting and Control Panel item, the most used first, then A to Z; as searching, an item that's also an app shows as the app.</summary>
    private List<ResultItem> AllSettings(DateTime now) =>
        _settings is null ? []
        : _settings.All(id => App.Usage.Bonus(id, now))
            .Where(e => !(e.Kind == SettingKind.ControlPanel && _appNames.Contains(e.Name)))
            .Where(e => _settingRows.ContainsKey(e.Id))
            .Select(e => _settingRows[e.Id].Row)
            .ToList();

    /// <summary>Marks the apps with windows open, from the latest look. True if any mark changed.</summary>
    private bool UpdateRunning()
    {
        var changed = false;
        foreach (var item in _items.Values)
        {
            var running = _running.Apps.ContainsKey(item.Id);
            if (item.IsRunning == running) continue;
            item.IsRunning = running;
            changed = true;
        }
        if (changed) UpdateCtrlAction();
        return changed;
    }

    /// <summary>
    /// Reads what the PC can do now (hibernation can be turned on or off at any time) and shows only that: in the
    /// power menu, and among the commands. True if anything changed.
    /// </summary>
    private bool UpdatePowerOptions()
    {
        var canSleep = Power.CanSleep;
        var canHibernate = Power.CanHibernate;
        var changed = canSleep != _canSleep || canHibernate != _canHibernate;
        _canSleep = canSleep;
        _canHibernate = canHibernate;
        SleepItem.Visibility = canSleep ? Visibility.Visible : Visibility.Collapsed;
        HibernateItem.Visibility = canHibernate ? Visibility.Visible : Visibility.Collapsed;
        return changed;
    }

    private bool IsAvailable(AppEntry entry) => entry.Id switch
    {
        SleepId => _canSleep,
        HibernateId => _canHibernate,
        _ => true,
    };

    private ResultItem AddCommand(AppEntry entry, string glyph)
    {
        var item = new ResultItem(entry, glyph);
        _items[entry.Id] = item;
        _entries.Add(entry);
        return item;
    }

    /// <summary>
    /// Shows what matches the search. Apps, commands and Settings are ranked here at once; files, then Outlook's mail,
    /// are searched off this thread and ranked among them by the same scores. A newer keystroke cancels a search
    /// still running.
    /// </summary>
    private async void Refresh()
    {
        _search?.Cancel();
        _search = null;
        _searchFailure = null;
        var query = Query.Text;
        if (_state.Mode != SearchMode.All)
        {
            RefreshMode(query);
            return;
        }
        EndBusy();
        var available = _entries.Where(IsAvailable).ToList();
        if (string.IsNullOrWhiteSpace(query))
        {
            // What you searched for and picked lately, then the apps you use most, each once.
            var recent = RecentRows();
            var byId = recent.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
            var used = Ranking.Rank(query, available, App.Usage, DateTime.Now);
            Show(RecentPicks.Lead([.. recent.Select(r => r.Id)], used, e => e.Id).Select(id => byId.GetValueOrDefault(id) ?? _items[id]).ToList(), query);
            return;
        }

        // Apps and commands, then Settings: sorting is stable, so an app keeps its place above a setting that scores the same.
        var apps = Ranking.Score(query, available, App.Usage, DateTime.Now, _words).Select(m => (Row: _items[m.Entry.Id], m.Score))
            .Concat(SearchSettings(query))
            .Concat(SearchPlaces(query))
            .OrderByDescending(m => m.Score)
            .ToList();
        WithRun(apps, query);
        var cancel = new CancellationTokenSource();
        _search = cancel;
        var files = App.Files is { } index ? FileRows(index, query, cancel.Token) : null;
        var mail = App.Settings.SearchMail && OutlookMail.Condition(query) is not null ? MailHits(query, cancel.Token) : null;
        var found = new List<(ResultItem Row, double Score)>();
        // Until this search's emails come in, the last search's stay, so typing a letter doesn't take every email out
        // of the list and put it back a moment later. Only while you're adding to or taking from what was searched:
        // then they're mostly the same emails. They rank no higher than the top row that isn't an email, so Enter
        // never opens one that may no longer match.
        var emails = mail is not null && _lastMail is { } last && Continues(last.Query, query)
            ? last.Hits.Select(h => (Row: MailRow(h, query), h.Score)).ToList()
            : [];
        if (mail is null) _lastMail = null;
        var shown = false;
        // Rows that come in after the list was drawn (files that took longer than FileWait, emails) go no higher than
        // the top row you saw, so Enter still opens it (see LateRows); nor do they take the selection from a row
        // you'd moved it to.
        var filesLate = false;
        var emailsLate = emails.Count > 0;
        void ShowFound()
        {
            var drawn = apps.Concat(filesLate ? [] : found).Concat(emailsLate ? [] : emails);
            var late = (filesLate ? found : []).Concat(emailsLate ? emails : []);
            Show(LateRows.Order(drawn, late), query, keepSelection: shown);
            shown = true;
        }
        try
        {
            if (files is not null)
            {
                if (await Task.WhenAny(files, Task.Delay(FileWait)) != files)
                {
                    if (cancel.IsCancellationRequested) return;
                    ShowFound();
                    filesLate = true;
                }
                found.AddRange(await files);
                if (cancel.IsCancellationRequested) return;
            }
            if (mail is not null)
            {
                // The index takes longer than files: what's found so far shows meanwhile, with the last emails.
                if (!mail.IsCompleted) ShowFound();
                try
                {
                    var hits = await mail;
                    if (cancel.IsCancellationRequested) return;
                    _lastMail = (query, hits);
                    emails = hits.Select(h => (Row: MailRow(h, query), h.Score)).ToList();
                }
                catch (MailSearchUnavailableException e)
                {
                    // Everything else is shown; the footer says why there's no mail among it.
                    if (cancel.IsCancellationRequested) return;
                    _lastMail = null;
                    emails = [];
                    _searchFailure = e.Message;
                }
                emailsLate |= shown;
            }
            ShowFound();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            App.Log(e);
            Show(apps.Select(m => m.Row).ToList(), query);
        }
    }

    /// <summary>
    /// Says <paramref name="what"/> is being waited on ("Searching mail…") once it's taken longer than
    /// <see cref="BusyAfter"/>. While it's already said, a newer search goes on saying it, without a flicker.
    /// </summary>
    private void BeginBusy(string what)
    {
        _busyPending = what;
        if (_busy is not null) _busy = what;
        else _busyTimer.Start();
    }

    private void EndBusy()
    {
        _busyTimer.Stop();
        _busyPending = null;
        if (_busy is null) return;
        _busy = null;
        UpdateFooter();
    }

    // ---- Modes ----

    /// <summary>What's searched: everything, or a mode, with mail's filters (see <see cref="SearchState"/>).</summary>
    private SearchState _state = SearchState.Everything;

    /// <summary>The signed-in user's email address, left out of the people to pick: you don't filter by yourself.</summary>
    private string? _me;

    /// <summary>How many rows a mode lists: more than everything mixed, as the list is all of one kind.</summary>
    private const int MaxModeRows = 50;

    private const string PersonPrefix = "person:";
    private const string PersonGlyph = "\uE77B";

    /// <summary>Whether a mode has anything to search: mail needs classic Outlook, and mail search turned on.</summary>
    private static bool CanEnter(SearchMode mode) => mode switch
    {
        SearchMode.Mail => App.Settings.SearchMail && MailSearch.OutlookPath is not null,
        _ => true,
    };

    /// <summary>A mode's glyph on its badge: the one its kind of thing shows elsewhere in the launcher.</summary>
    private static string ModeGlyphOf(SearchMode mode) => mode switch
    {
        SearchMode.Apps => "\uE71D",
        SearchMode.Files => "\uE8B7",
        SearchMode.Mail => MailGlyph,
        SearchMode.Settings => SettingsGlyph,
        SearchMode.Run => RunGlyph,
        _ => "",
    };

    /// <summary>
    /// Puts the search in <paramref name="state"/>, with <paramref name="text"/> typed, and shows it: a mode's badge
    /// leads the field, as Spotlight's does; in mail, the filters' tokens follow it, as Mail on the Mac shows them
    /// ("From Abena Mensah"); while a person is picked for one, its token is the field, typed into ("From ab▌"); and
    /// the field says what it searches.
    /// </summary>
    private void Show(SearchState state, string text)
    {
        _state = state;
        _lastMail = null;
        ModeTokens.Visibility = state.Mode == SearchMode.All ? Visibility.Collapsed : Visibility.Visible;
        ModeGlyph.Glyph = ModeGlyphOf(state.Mode);
        ShowModeIcon();
        ModeName.Text = SearchModes.Name(state.Mode);
        var filters = state.Filters;
        ShowToken(FilterToken1, FilterRole1, FilterName1, filters.Count > 0 ? filters[0] : null);
        ShowToken(FilterToken2, FilterRole2, FilterName2, filters.Count > 1 ? filters[1] : null);
        ShowField(state.Picking);
        Query.PlaceholderText = state.Placeholder;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Query, state.AccessibleName);
        // Setting the same text raises nothing, so the search is run here; otherwise the change runs it.
        if (Query.Text == text) Refresh();
        else Query.Text = text;
    }

    /// <summary>Run's badge shows Run's own icon, once it's read, in place of its glyph.</summary>
    private void ShowModeIcon()
    {
        var icon = _state.Mode == SearchMode.Run ? _runIcon : null;
        ModeIcon.Source = icon;
        ModeIcon.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
        ModeGlyph.Visibility = icon is null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A filter's token: its side ("From"), then its person; hidden for none.</summary>
    private static void ShowToken(Border token, TextBlock role, TextBlock name, MailFilter? filter)
    {
        token.Visibility = filter is null ? Visibility.Collapsed : Visibility.Visible;
        if (filter is null) return;
        role.Text = SearchModes.Name(filter.Role);
        name.Text = filter.Name;
        name.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// The field as a token while a person is picked for <paramref name="picking"/>'s side: its side ("From"), then
    /// what's typed, at a token's size, the token as wide as the text. Otherwise the plain field, filling the row.
    /// </summary>
    private void ShowField(MailRole? picking)
    {
        var inToken = picking is not null;
        FieldPill.Visibility = FieldRole.Visibility = inToken ? Visibility.Visible : Visibility.Collapsed;
        FieldRole.Text = picking is { } role ? SearchModes.Name(role) : "";
        // A token's height and padding, as the others have.
        Field.Height = inToken ? (double)Root.Resources["TokenHeight"] : double.NaN;
        FieldContent.Margin = inToken ? new Thickness(8, 0, 8, 0) : new Thickness(0);
        Field.HorizontalAlignment = inToken ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        Query.InToken = inToken;
    }

    /// <summary>
    /// Shows what a mode finds: only its kind of thing, and something even before anything's typed (the apps you use
    /// most, the documents you opened last, the newest emails, the people on emails lately, Settings' main pages). The
    /// rows of the last search stay until the new ones come in, so the list doesn't empty and fill as you type.
    /// </summary>
    private async void RefreshMode(string query)
    {
        var cancel = new CancellationTokenSource();
        _search = cancel;
        var now = DateTime.Now;
        // Outlook's index can take seconds, and the last search's rows stay meanwhile: the footer says it's searching.
        if (_state.Mode == SearchMode.Mail) BeginBusy("Searching mail…");
        else EndBusy();
        try
        {
            List<ResultItem> rows;
            switch (_state.Mode)
            {
                // Apps and Settings list everything they have, as Start's All apps does: they're known already, and
                // the list draws only the rows in view.
                case SearchMode.Apps:
                    var apps = _entries.Where(e => e.Kind == EntryKind.App).ToList();
                    rows = Ranking.Rank(query, apps, App.Usage, now, _words).Select(e => _items[e.Id]).ToList();
                    break;
                case SearchMode.Settings:
                    rows = query.Trim().Length == 0
                        ? AllSettings(now)
                        : SearchSettings(query, minLength: 1, max: int.MaxValue, settingMinLength: 1).Select(m => m.Row).ToList();
                    break;
                case SearchMode.Files:
                    if (App.Files is not { } files)
                    {
                        rows = [];
                        break;
                    }
                    rows = query.Trim().Length == 0
                        ? await FileRows(files, files.Recent(MaxModeRows), cancel.Token)
                        // File Explorer's places are folders too: This PC, the Recycle Bin.
                        : SearchPlaces(query).Concat(await FileRows(files, query, cancel.Token, MaxModeRows))
                            .OrderByDescending(m => m.Score).Select(m => m.Row).ToList();
                    break;
                case SearchMode.Mail when _state.Picking is { } role:
                    var people = await MailSearch.People(query, role, _state.Filters, _me, cancel.Token);
                    if (MailIcon is not null) await FileIcons.Ensure([MailIcon]);
                    // An address typed in full is offered even if it isn't on a recent email.
                    var typed = query.Trim();
                    if (typed.Contains('@') && !typed.Contains(' ') && !people.Any(p => p.Address.Equals(typed, StringComparison.OrdinalIgnoreCase)))
                        people.Add(new Person(typed, typed, 0, DateTime.MinValue));
                    rows = people.Take(MaxModeRows).Select(PersonRow).ToList();
                    break;
                case SearchMode.Mail:
                    var hits = await MailHits(query, cancel.Token, minLength: 0, _state.Filters);
                    rows = hits.Take(MaxModeRows).Select(h => MailRow(h, query)).ToList();
                    break;
                case SearchMode.Run:
                    // What's typed, to run as it is; then the commands run lately that start with it, as Run's box
                    // suggests them; with nothing typed, all of them.
                    var typedCommand = query.Trim();
                    rows = (typedCommand.Length > 0 ? [typedCommand] : new List<string>())
                        .Concat(RunBox.History().Starting(query))
                        .Take(MaxModeRows)
                        .Select(RunRow)
                        .ToList();
                    break;
                default:
                    return;
            }
            if (cancel.IsCancellationRequested) return;
            Show(rows, query, offerWeb: false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (MailSearchUnavailableException e)
        {
            // Said in place of the results, so it can't pass for a search that found nothing.
            if (cancel.IsCancellationRequested) return;
            _searchFailure = e.Message;
            Show([], query, offerWeb: false);
        }
        catch (Exception e)
        {
            App.Log(e);
            if (cancel.IsCancellationRequested) return;
            _searchFailure = $"{SearchModes.Name(_state.Mode)} couldn't be searched";
            Show([], query, offerWeb: false);
        }
        finally
        {
            if (_search == cancel) EndBusy();
        }
    }

    /// <summary>
    /// A person's row: their name, and their address on the right. Outlook's icon, as emails have, since Outlook
    /// gives no other program its people's pictures. Enter (or Ctrl+Enter) picks them for the filter.
    /// </summary>
    private static ResultItem PersonRow(Person person)
    {
        var row = new ResultItem(new AppEntry(PersonPrefix + person.Address, person.Name, EntryKind.Person), PersonGlyph, person.Address);
        if (MailIcon is null) return row;
        if (FileIcons.TryGet(MailIcon) is { } icon) row.Icon = icon;
        else FileIcons.FillWhenRead(row, MailIcon);
        return row;
    }

    /// <summary>Finds files, then has their icons ready (they nearly always are already), so rows show them from the start.</summary>
    private static async Task<List<(ResultItem Row, double Score)>> FileRows(FileSearch files, string query, CancellationToken cancel,
        int limit = MaxFiles)
    {
        var hits = await files.Search(query, limit, cancel);
        cancel.ThrowIfCancellationRequested();
        await Task.WhenAll(
            FileIcons.Ensure(hits.Select(h => FileIconKey.For(h.Path, h.Attributes))),
            FileThumbnails.Ensure(hits.Select(h => (h.Path, h.Attributes))));
        return hits.Select(h => (FileRow(files, h), h.Score)).ToList();
    }

    /// <summary>Rows for files already found (the documents opened last), with their icons ready, as for a search.</summary>
    private static async Task<List<ResultItem>> FileRows(FileSearch files, List<FileHit> hits, CancellationToken cancel)
    {
        await Task.WhenAll(
            FileIcons.Ensure(hits.Select(h => FileIconKey.For(h.Path, h.Attributes))),
            FileThumbnails.Ensure(hits.Select(h => (h.Path, h.Attributes))));
        cancel.ThrowIfCancellationRequested();
        return hits.Select(h => FileRow(files, h)).ToList();
    }

    /// <summary>
    /// An email's icon: Outlook's, as an app's row shows its own, so an email reads as Outlook's at a glance. Read
    /// from Outlook's program, as a file's icon is; the mail glyph stands in until it's read, or if there's none.
    /// People's pictures aren't shown: Outlook gives no other program its people's photos.
    /// </summary>
    private static readonly string? MailIcon = MailSearch.OutlookPath is { } outlook ? FileIconKey.For(outlook, FileAttributes.Normal) : null;

    private const string MailGlyph = "";

    private const string MailPrefix = "mail:";

    /// <summary>Finds emails in Outlook's mail (see <see cref="MailSearch"/>), with their icon ready.</summary>
    private static async Task<List<MailHit>> MailHits(string query, CancellationToken cancel,
        int minLength = OutlookMail.MinQueryLength, IReadOnlyList<MailFilter>? filters = null)
    {
        var search = MailSearch.Search(query, MaxMail, cancel, minLength, filters);
        await Task.WhenAll(search, MailIcon is null ? Task.CompletedTask : FileIcons.Ensure([MailIcon]));
        return await search;
    }

    /// <summary>The last emails found, and what was typed to find them: shown until the next search's come in.</summary>
    private (string Query, List<MailHit> Hits)? _lastMail;

    /// <summary>
    /// Whether <paramref name="now"/> is <paramref name="before"/> typed on or back from ("wed" to "wedd", or back):
    /// then the emails found are mostly the same.
    /// </summary>
    private static bool Continues(string before, string now)
    {
        before = before.Trim();
        now = now.Trim();
        return now.StartsWith(before, StringComparison.CurrentCultureIgnoreCase) || before.StartsWith(now, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>
    /// An email's row, laid out as Spotlight lays one out: Outlook's icon; who it's from in bold, then its subject;
    /// under them, the start of its text; and on the right, when it came. The words of <paramref name="query"/> are
    /// set apart where they start a word, as Start's search does.
    /// </summary>
    private static ResultItem MailRow(MailHit hit, string query)
    {
        var row = new ResultItem(new AppEntry(MailPrefix + hit.EntryId, hit.Subject, EntryKind.Mail), MailGlyph,
            hit.Received == DateTime.MinValue ? "" : OutlookMail.When(hit.Received, DateTime.Now, System.Globalization.CultureInfo.CurrentCulture))
        {
            Heading = Highlighted.Of(hit.Subject, query, lead: hit.From),
            Preview = hit.Preview.Length > 0 ? Highlighted.Of(hit.Preview, query) : null,
        };
        if (MailIcon is null) return row;
        if (FileIcons.TryGet(MailIcon) is { } icon) row.Icon = icon;
        else FileIcons.FillWhenRead(row, MailIcon);
        return row;
    }

    /// <summary>
    /// Shows the rows, the first selected; with <paramref name="keepSelection"/>, a row you'd moved the selection to
    /// stays selected (if it's still there). With nothing found, a web search for what was typed is offered instead
    /// of a dead end, unless <paramref name="offerWeb"/> is false (in a mode, which searches only its own kind).
    /// </summary>
    private void Show(List<ResultItem> rows, string query, bool keepSelection = false, bool offerWeb = true)
    {
        var selected = keepSelection && Results.SelectedIndex > 0 ? Results.SelectedItem as ResultItem : null;
        if (_state.Mode == SearchMode.All) rows = WithModes(rows, query);
        if (_failed is { } failed)
        {
            if (failed.Failure.Shows(_state, query)) rows = FailedLaunch.Lead(rows, failed.Row, r => r.Id, failed.Failure.Id);
            else ClearFailure();
        }
        if (rows.Count == 0 && offerWeb && HasApps && WebSearchRow(query) is { } web) rows = [web];
        Results.ItemsSource = rows;
        if (rows.Count > 0) Results.SelectedIndex = selected is not null && rows.IndexOf(selected) is >= 0 and var at ? at : 0;
        // A failed search says why, in place of the rows; "No results" waits until the apps have been read.
        var message = ResultsStatus.Empty(rows.Count, query, _searchFailure);
        NoResults.Text = message ?? "";
        NoResults.Visibility = message is not null && (HasApps || _searchFailure is not null) ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
        UpdateCtrlAction();
        IgnorePointerUntilItMoves();
    }

    /// <summary>
    /// <paramref name="rows"/> with the modes offered for what's typed. Asked for by name ("search mail"), they lead;
    /// suggested by the start of a mode's name ("ma"), they go just below the top row: in view, but never taking
    /// Enter from the best match.
    /// </summary>
    private List<ResultItem> WithModes(List<ResultItem> rows, string query)
    {
        ResultItem RowOf((SearchMode Mode, MailRole? Role, string Name) o) => _modeRows[ModePrefix + SearchModes.Shortcut(o.Mode, o.Role)].Row;
        var named = SearchModes.Named(query).Where(o => CanEnter(o.Mode)).Select(RowOf).ToList();
        var suggested = SearchModes.Suggest(query).Where(o => CanEnter(o.Mode)).Select(RowOf).Except(named).ToList();
        if (named.Count == 0 && suggested.Count == 0) return rows;
        var withModes = new List<ResultItem>(rows);
        withModes.InsertRange(Math.Min(1, withModes.Count), suggested);
        withModes.InsertRange(0, named);
        return withModes;
    }

    /// <summary>
    /// New rows under a pointer that's resting there (on the launcher's opening, or as you type) would light up as
    /// though pointed at, a second highlight beside the selection. As in Raycast and Spotlight, the rows take no
    /// notice of the pointer until it moves; a turn of the wheel still scrolls them, and a click wakes them.
    /// </summary>
    private void IgnorePointerUntilItMoves() => Results.IsHitTestVisible = false;

    /// <summary>Where the pointer last was in the window, so a move can be told from rows changing under it.</summary>
    private Windows.Foundation.Point? _pointerAt;

    private void Root_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var at = e.GetCurrentPoint(Root).Position;
        if (!Results.IsHitTestVisible && at != _pointerAt) Results.IsHitTestVisible = true;
        _pointerAt = at;
    }

    /// <summary>While the rows ignore the pointer, its wheel reaches the window instead: it scrolls them all the same.</summary>
    private void Root_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (Results.IsHitTestVisible) return;
        Results.IsHitTestVisible = true;
        if (Descendant<ScrollViewer>(Results) is not { } scroller) return;
        // A notch of the wheel (120) scrolls 48 pixels, about a row.
        var delta = e.GetCurrentPoint(Root).Properties.MouseWheelDelta;
        scroller.ChangeView(null, scroller.VerticalOffset - delta * 0.4, null);
        e.Handled = true;
    }

    private static T? Descendant<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (Descendant<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    /// <summary>"Search the web for “…”", with the site in its detail; null if web search is turned off.</summary>
    private static ResultItem? WebSearchRow(string query)
    {
        if (WebSearch.Url(App.Settings.WebSearch, query) is not { } url) return null;
        return new ResultItem(new AppEntry(WebSearchId, $"Search the web for \u201C{query.Trim()}\u201D", EntryKind.Command), "\uE774", WebSearch.Site(url));
    }

    private const string SettingsGlyph = "\uE713";

    /// <summary>
    /// A file's row, with the icon File Explorer shows for it, and for an image or video, its thumbnail with the icon
    /// as a badge. Both are read before the row is made; a plain file or folder glyph stands in only if reading the
    /// icon took too long, and the icon alone if the thumbnail did, until they're done.
    /// </summary>
    private static ResultItem FileRow(FileSearch files, FileHit hit)
    {
        var row = new ResultItem(
            new AppEntry(hit.Path, hit.Name, hit.IsFolder ? EntryKind.Folder : EntryKind.File),
            hit.IsFolder ? "\uE8B7" : "\uE8A5",
            files.Activity(hit.Path) ?? "")
        {
            Location = files.Location(hit.Path),
        };
        var key = FileIconKey.For(hit.Path, hit.Attributes);
        if (FileIcons.TryGet(key) is { } icon) row.Icon = icon;
        else FileIcons.FillWhenRead(row, key);
        if (FileThumbnails.Wants(hit.Path, hit.Attributes))
        {
            if (FileThumbnails.TryGet(hit.Path) is { } thumbnail) row.Thumbnail = thumbnail;
            else FileThumbnails.FillWhenRead(row, hit.Path);
        }
        return row;
    }

    /// <summary>How many recent picks lead the list when nothing's typed.</summary>
    private const int RecentShown = 3;

    /// <summary>
    /// The rows of what you searched for and picked lately (see <see cref="RecentPicks"/>), newest first, for the
    /// empty list: each as its row in a search, leaving out what's gone since (an app uninstalled, a file deleted).
    /// </summary>
    private List<ResultItem> RecentRows()
    {
        var rows = new Dictionary<string, ResultItem>(StringComparer.OrdinalIgnoreCase);
        bool StillThere(RecentPick pick)
        {
            if (RowOf(pick) is not { } row) return false;
            rows[pick.Id] = row;
            return true;
        }
        return App.Recent.Latest(RecentShown, StillThere).Select(p => rows[p.Id]).ToList();
    }

    /// <summary>A recent pick's row, as a search shows it; null if it's not there any more.</summary>
    private ResultItem? RowOf(RecentPick pick)
    {
        switch (pick.Kind)
        {
            case EntryKind.App:
                return _items.TryGetValue(pick.Id, out var app) && app.Entry.Kind == EntryKind.App ? app : null;
            case EntryKind.Setting:
                return _settingRows.TryGetValue(pick.Id, out var setting) ? setting.Row : null;
            case EntryKind.Place:
                return _placeRows.GetValueOrDefault(pick.Id);
            case EntryKind.File or EntryKind.Folder when App.Files is { } files && AttributesOf(pick) is { } attributes:
                return FileRow(files, new FileHit(pick.Id, pick.Name, attributes, pick.At, 0));
            default:
                return null;
        }
    }

    /// <summary>
    /// A recent file's or folder's attributes, for its icon; null if it's gone. A document in the cloud, or on another
    /// PC, is taken to be there: checking could keep the list waiting on the network.
    /// </summary>
    private static FileAttributes? AttributesOf(RecentPick pick)
    {
        var isFolder = pick.Kind == EntryKind.Folder;
        if (OfficeRecent.IsWeb(pick.Id) || pick.Id.StartsWith(@"\\", StringComparison.Ordinal))
            return isFolder ? FileAttributes.Directory : FileAttributes.Normal;
        try
        {
            var attributes = File.GetAttributes(pick.Id);
            return (attributes & FileAttributes.Directory) != 0 == isFolder ? attributes : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The footer's notice, when something needs saying (see <see cref="ResultsStatus.Footer"/>).</summary>
    private void UpdateFooter()
    {
        // A failed search with rows shown (mail, among everything else) is said here; with none, in the list's place.
        var searchFailure = Results.Items.Count > 0 ? _searchFailure : null;
        NoticeText.Text = ResultsStatus.Footer(_notice, searchFailure, _busy, HasApps);
        NoticeText.Visibility = NoticeText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>What Ctrl+Enter does for a row, if it does something other than Enter (see <see cref="Open"/>); else null.</summary>
    private static string? CtrlAction(ResultItem item) => item.Entry.Kind switch
    {
        _ when IsRunRow(item) => "Run as administrator",
        EntryKind.App when item.IsRunning => "New window",
        EntryKind.File or EntryKind.Folder => OfficeRecent.IsWeb(item.Id) ? "Open folder in browser" : "Show in folder",
        _ => null,
    };

    /// <summary>
    /// While Ctrl is held, the end of the search field says what Ctrl+Enter does to the selected row; nothing, for a
    /// row where it does the same as Enter. It follows the selection, and goes when Ctrl does.
    /// </summary>
    private void UpdateCtrlAction()
    {
        var action = _ctrlHeld && _open && Results.SelectedItem is ResultItem row ? CtrlAction(row) : null;
        CtrlHintAction.Text = action ?? "";
        CtrlHint.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static bool IsCtrl(VirtualKey key) => key is VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl;

    /// <summary>Ctrl going down starts the wait for a hold; any other key means it's a modifier, and ends the wait.</summary>
    private void Root_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!IsCtrl(e.Key)) _ctrlTimer.Stop();
        else if (!e.KeyStatus.WasKeyDown && !_ctrlHeld) _ctrlTimer.Start();
    }

    private void Root_PreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (IsCtrl(e.Key)) EndCtrlHold();
    }

    private void EndCtrlHold()
    {
        _ctrlTimer.Stop();
        _ctrlHeld = false;
        UpdateCtrlAction();
    }

    private IEnumerable<FlyoutBase> Menus =>
        new[] { AccountButton, MoreButton, PowerButton }.Select(b => b.Flyout).OfType<FlyoutBase>();

    private bool HasApps => _entries.Any(e => e.Kind == EntryKind.App);

    private static bool CtrlDown() =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;

    private void Query_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = CtrlDown();
        switch (e.Key)
        {
            case VirtualKey.Down:
            case VirtualKey.N when ctrl:
            case VirtualKey.J when ctrl:
                Move(1);
                break;
            case VirtualKey.Up:
            case VirtualKey.P when ctrl:
            case VirtualKey.K when ctrl:
                Move(-1);
                break;
            case VirtualKey.PageDown:
                Move(PageRows);
                break;
            case VirtualKey.PageUp:
                Move(-PageRows);
                break;
            case VirtualKey.Enter:
                if (Results.SelectedItem is ResultItem item) Open(item, newWindow: ctrl);
                break;
            case VirtualKey.Escape:
                // Clears what's typed, then leaves the mode, then closes.
                if (Query.Text.Length > 0) Query.Text = "";
                else if (_state.Mode != SearchMode.All && !(_state.Mode == SearchMode.Run && _openedForRun)) Show(SearchState.Everything, "");
                else HideLauncher();
                break;
            case VirtualKey.Back when Query.Text.Length == 0 && !ctrl:
                // Backspace in an empty field takes off the last token, then the mode's badge.
                if (_state.Back() is not { } back) return;
                Show(back, "");
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Move(int by)
    {
        var count = Results.Items.Count;
        if (count == 0) return;
        var index = Results.SelectedIndex;
        // Single steps wrap around the ends; page jumps stop at them.
        index = Math.Abs(by) == 1 ? (index + by + count) % count : Math.Clamp(index + by, 0, count - 1);
        Results.SelectedIndex = index;
    }

    private void Results_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Results.SelectedItem is { } item) Results.ScrollIntoView(item);
        UpdateCtrlAction();
    }

    private void Results_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ResultItem item) Open(item, newWindow: CtrlDown());
    }

    /// <summary>
    /// Runs a command, or opens an app. An app with windows open is switched to, as from the taskbar, unless
    /// <paramref name="newWindow"/> (Ctrl) asks for it to be started again.
    /// </summary>
    private void Open(ResultItem item, bool newWindow = false)
    {
        _pickedFrom = (_state, Query.Text);
        App.RecordPick(Query.Text, item.Entry);
        if (item.Entry.Kind is EntryKind.File or EntryKind.Folder)
        {
            // Enter opens it; Ctrl+Enter opens the folder it's in, with it selected.
            App.RecordLaunch(item.Id);
            HideLauncher();
            var path = item.Id;
            Launch(item, item.Entry.Name, () => (newWindow ? FileSearch.Reveal(path) : FileSearch.Open(path)).GetAwaiter().GetResult());
            return;
        }

        if (item.Entry.Kind == EntryKind.Mail)
        {
            // Not counted for ranking: an email is rarely opened twice, and they'd fill the usage book.
            HideLauncher();
            var entryId = item.Id[MailPrefix.Length..];
            Launch(item, item.Entry.Name, () => MailSearch.Open(entryId).GetAwaiter().GetResult());
            return;
        }

        if (IsRunRow(item))
        {
            // As Windows' Run runs it; Ctrl+Enter (or Run's Ctrl+Shift+Enter) as administrator.
            HideLauncher();
            var command = item.Id[RunPrefix.Length..];
            Launch(item, command, () => RunBox.Run(command, admin: newWindow), LaunchFailure.RunMessage);
            return;
        }

        if (_modeRows.TryGetValue(item.Id, out var offer))
        {
            // Into the mode, as typing its shortcut does.
            Show(_state.Enter(offer.Mode, offer.Role), "");
            return;
        }

        if (item.Entry.Kind == EntryKind.Person)
        {
            // They're the filter's person; the emails from (or to) them are listed, to search on.
            Show(_state.Pick(item.Entry.Name, item.Id[PersonPrefix.Length..]), "");
            return;
        }

        if (item.Entry.Kind == EntryKind.Place)
        {
            // In File Explorer, by its shell name ("shell:RecycleBinFolder").
            App.RecordLaunch(item.Id);
            HideLauncher();
            var target = item.Id;
            Launch(item, item.Entry.Name, () => FileSearch.Open(target).GetAwaiter().GetResult());
            return;
        }

        if (item.Entry.Kind == EntryKind.Setting)
        {
            if (!_settingRows.TryGetValue(item.Id, out var setting)) return;
            App.RecordLaunch(item.Id);
            HideLauncher();
            Launch(item, item.Entry.Name, () => WindowsSettings.Open(setting.Entry));
            return;
        }

        switch (item.Id)
        {
            case QuitId:
                App.Quit();
                return;
            case StartupId:
                App.SetStartWithWindows(!App.Settings.StartWithWindows);
                UpdateStartupCommand();
                return;
            case SettingsId:
                HideThen(OpenSettingsFile);
                return;
            case LockId:
                HideThen(Power.Lock);
                return;
            case SleepId:
                HideThen(Power.Sleep);
                return;
            case HibernateId:
                HideThen(Power.Hibernate);
                return;
            case WebSearchId:
                if (WebSearch.Url(App.Settings.WebSearch, Query.Text) is not { } url) return;
                HideThen(() =>
                {
                    PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                });
                return;
            case ShutDownId:
                ConfirmShutDown();
                return;
        }

        App.RecordLaunch(item.Id);
        if (!newWindow && _running.Apps.TryGetValue(item.Id, out var window))
        {
            HideLauncher(returnFocus: false);
            if (RunningApps.SwitchTo(window)) return;
            // Closed since the launcher opened: start it instead.
            ReturnFocus();
        }
        else
        {
            HideLauncher();
        }
        Launch(item, item.Entry.Name, () => AppIndex.Launch(item.Id));
    }

    private static void OpenSettingsFile()
    {
        try
        {
            Process.Start(new ProcessStartInfo(App.SettingsPath) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Nothing is set to open .json files.
            Process.Start("notepad.exe", $"\"{App.SettingsPath}\"")?.Dispose();
        }
    }

    /// <summary>
    /// Opens what you picked (<paramref name="item"/>) off the UI thread. The launcher is out of the way by then, so a
    /// failure would look like nothing happening: it comes back to say so on its row instead, or says so the next time
    /// it opens (see <see cref="FailedLaunch"/>). A command run as Run does says what Run would (<paramref name="message"/>).
    /// </summary>
    private void Launch(ResultItem item, string name, Action action, Func<string, int?, string?>? message = null)
    {
        var started = DateTime.UtcNow;
        var pickedFrom = _pickedFrom;
        Task.Run(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                App.Log(e);
                if ((message ?? LaunchFailure.Message)(name, ErrorOf(e)) is not { } said) return;
                var atOnce = LaunchFailure.ShowsAtOnce(DateTime.UtcNow - started);
                DispatcherQueue.TryEnqueue(() => SayLaunchFailed(item, said, atOnce, pickedFrom));
            }
        });
    }

    private static int? ErrorOf(Exception e) => e is System.ComponentModel.Win32Exception win32 ? win32.NativeErrorCode : LaunchFailure.ErrorOf(e.HResult);

    /// <summary>
    /// Marks <paramref name="item"/>'s row with why it couldn't be opened, and has it lead the list: back where it was
    /// picked, with the launcher brought back to show it, if that was a moment ago; otherwise in the search that's
    /// open, or the empty list the next time it opens.
    /// </summary>
    private void SayLaunchFailed(ResultItem item, string message, bool atOnce, (SearchState State, string Query) pickedFrom)
    {
        ClearFailure();
        var failure = FailedLaunch.Of(item.Id, message, atOnce, _open, pickedFrom, (_state, Query.Text));
        item.Error = message;
        _failed = (failure, item);
        if (_open || !atOnce)
        {
            // Listed again now: in front of you, or while closed, so the next open shows it drawn.
            Refresh();
            return;
        }
        Show(failure.State, failure.Query);
        ShowLauncher(redrawn: true);
    }

    private void ClearFailure()
    {
        if (_failed is { } failed) failed.Row.Error = null;
        _failed = null;
    }

    private static void Run(Action action) => Task.Run(() =>
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    });

    private void UpdateStartupCommand()
    {
        _startupCommand.Detail = App.Settings.StartWithWindows ? "On" : "Off";
    }

    // ---- Run ----

    private static bool IsRunRow(ResultItem item) => item.Entry.Kind == EntryKind.Command && item.Id.StartsWith(RunPrefix, StringComparison.Ordinal);

    /// <summary>
    /// A command's row: the command, as typed, with the icon of the program it runs if that's on the PATH or in App
    /// Paths ("cmd /k dir" shows Command Prompt's); otherwise Run's own. Paths aren't looked at: one on the network
    /// can take seconds to answer.
    /// </summary>
    private static ResultItem RunRow(string command)
    {
        var row = new ResultItem(new AppEntry(RunPrefix + command, command, EntryKind.Command), RunGlyph, "Run");
        var first = RunBox.Expand(command).Split(' ', 2)[0];
        if (RunBox.Targets.FindProgram(first) is not { } program)
        {
            row.Icon = _runIcon;
            return row;
        }
        var icon = FileIconKey.For(program, FileAttributes.Normal);
        if (FileIcons.TryGet(icon) is { } image) row.Icon = image;
        else FileIcons.FillWhenRead(row, icon);
        return row;
    }

    /// <summary>
    /// Adds a row to run what's typed to everyday search's <paramref name="rows"/>, when Run would open it (see
    /// <see cref="RunTargets.Offer"/>): first, when it's clearly a command; for a program's name, on its own
    /// or with arguments ("regedit", "cmd /k dir"), only if nothing's found as typed, and then above the guesses.
    /// </summary>
    private static void WithRun(List<(ResultItem Row, double Score)> rows, string query)
    {
        switch (RunBox.Targets.Offer(RunBox.Expand(query)))
        {
            case RunOffer.Command:
                rows.Insert(0, (RunRow(query.Trim()), Math.Max(rows.Count > 0 ? rows[0].Score : 0, Matcher.Exact) + 1));
                break;
            case RunOffer.Program when !rows.Any(r => r.Score > Matcher.Guess):
                rows.Insert(0, (RunRow(query.Trim()), Matcher.Guess + 1));
                break;
        }
    }

    // ---- File Explorer's places ----

    /// <summary>File Explorer's places this PC has (see <see cref="SystemPlaces"/>), named in your language; none until read.</summary>
    private IReadOnlyList<SystemPlace> _places = [];

    /// <summary>Their rows, by shell name.</summary>
    private readonly Dictionary<string, ResultItem> _placeRows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Says when the Recycle Bin fills or empties, for its icon.</summary>
    private RecycleBinWatcher? _recycleBin;

    /// <summary>
    /// Reads the places and makes their rows: the name File Explorer shows, its icon, and "File Explorer" on the right,
    /// where an app says "Application".
    /// </summary>
    private async Task LoadPlaces()
    {
        try
        {
            var places = await ShellPlaces.Load();
            await FileIcons.Ensure(places.Select(p => p.Target));
            foreach (var place in places)
            {
                var row = new ResultItem(new AppEntry(place.Target, place.Name, EntryKind.Place), "\uE8B7", "File Explorer");
                if (FileIcons.TryGet(place.Target) is { } icon) row.Icon = icon;
                else FileIcons.FillWhenRead(row, place.Target);
                _placeRows[place.Target] = row;
            }
            _places = places;
            // The Recycle Bin's icon shows whether it's empty: read afresh now (it may have changed while the
            // launcher wasn't running) and whenever the bin changes, never from a cache.
            if (_placeRows.ContainsKey(RecycleBin.Target))
            {
                _recycleBin = new RecycleBinWatcher(() => DispatcherQueue.TryEnqueue(ReloadRecycleBinIcon));
                ReloadRecycleBinIcon();
            }
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    }

    private async void ReloadRecycleBinIcon()
    {
        try
        {
            if (await FileIcons.Reload(RecycleBin.Target) && _placeRows.TryGetValue(RecycleBin.Target, out var row)
                && FileIcons.TryGet(RecycleBin.Target) is { } icon)
                row.Icon = icon;
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    }

    /// <summary>The places that match, scored on the apps' scale, raised by use as apps are.</summary>
    private IEnumerable<(ResultItem Row, double Score)> SearchPlaces(string query)
    {
        var now = DateTime.Now;
        return SystemPlaces.Search(_places, query, target => App.Usage.Bonus(target, now))
            .Where(h => _placeRows.ContainsKey(h.Place.Target))
            .Select(h => (_placeRows[h.Place.Target], h.Score));
    }

    private async Task LoadAccount()
    {
        try
        {
            if (await Account.Load(PictureDips) is not { } account) return;
            _me = account.Email;
            if (account.Name is { } name)
            {
                Picture.DisplayName = name;
                ToolTipService.SetToolTip(AccountButton, name);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(AccountButton, name);
                // Who's signed in, at the top of the account menu, as in Start.
                Identity.Show(account);
                Identity.Visibility = IdentitySeparator.Visibility = Visibility.Visible;
            }
            if (account.Picture is not null) Picture.ProfilePicture = account.Picture;
        }
        catch (Exception e)
        {
            // No picture or name: the circle stays the generic person.
            App.Log(e);
        }
    }

    // ---- Footer menus ----

    private void Flyout_Closed(object? sender, object e)
    {
        if (_open) Query.Focus(FocusState.Programmatic);
    }

    private void AccountSettings_Click(object sender, RoutedEventArgs e) => HideThen(() =>
        Process.Start(new ProcessStartInfo("ms-settings:yourinfo") { UseShellExecute = true })?.Dispose());

    private void Lock_Click(object sender, RoutedEventArgs e) => HideThen(Power.Lock);

    private void SignOut_Click(object sender, RoutedEventArgs e) => HideThen(Power.SignOut);

    private void Sleep_Click(object sender, RoutedEventArgs e) => HideThen(Power.Sleep);

    private void Hibernate_Click(object sender, RoutedEventArgs e) => HideThen(Power.Hibernate);

    private void ShutDown_Click(object sender, RoutedEventArgs e) => HideThen(Power.ShutDown);

    private void Restart_Click(object sender, RoutedEventArgs e) => HideThen(Power.Restart);

    private void LauncherSettings_Click(object sender, RoutedEventArgs e) => HideThen(OpenSettingsFile);

    private void Quit_Click(object sender, RoutedEventArgs e) => App.Quit();

    /// <summary>
    /// Asks before shutting down: Shut down is the default button, so Enter twice does it, and Esc backs out.
    /// </summary>
    private async void ConfirmShutDown()
    {
        if (_dialog is not null) return;
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = "Shut down your PC?",
            Content = "Open apps will close.",
            PrimaryButtonText = "Shut down",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        _dialog = dialog;
        var result = await dialog.ShowAsync();
        _dialog = null;
        if (result == ContentDialogResult.Primary) HideThen(Power.ShutDown);
        else if (_open) Query.Focus(FocusState.Programmatic);
    }

    /// <summary>Gets out of the way first, then does it off the UI thread (sleeping, for one, only returns on wake).</summary>
    private void HideThen(Action action)
    {
        HideLauncher();
        Run(action);
    }
}
