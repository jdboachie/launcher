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

    private readonly HWND _hwnd;
    private readonly Dictionary<string, ResultItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AppEntry> _entries = [];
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
        Query.TextChanged += (_, _) => Refresh();
        Query.MenuClosed += Flyout_Closed;

        AddCommand(new AppEntry(QuitId, "Quit Launcher", EntryKind.Command), "");
        AddCommand(new AppEntry(SettingsId, "Open Launcher Settings", EntryKind.Command), "");
        _startupCommand = AddCommand(new AppEntry(StartupId, "Start Launcher with Windows", EntryKind.Command), "");
        UpdateStartupCommand();
        // Power commands, like Start's power menu; sleep and hibernate show only while the PC supports them.
        AddCommand(new AppEntry(LockId, "Lock", EntryKind.Command), "");
        AddCommand(new AppEntry(SleepId, "Sleep", EntryKind.Command), "");
        AddCommand(new AppEntry(HibernateId, "Hibernate", EntryKind.Command), "");
        AddCommand(new AppEntry(ShutDownId, "Shut Down", EntryKind.Command), "");
        UpdatePowerOptions();
        Refresh();
        _runningApps = new RunningApps(snapshot => DispatcherQueue.TryEnqueue(() =>
        {
            _running = snapshot;
            if (_open) UpdateRunning();
        }));
        _ = LoadAccount();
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

    /// <summary>
    /// Puts the launcher in front, centred on the monitor under the pointer. Between opens the window stays shown
    /// but cloaked (see <see cref="Native.Cloak"/>), so its content is already rendered and appears with it.
    /// </summary>
    public void ShowLauncher()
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
        if (_rendered && !marksChanged) Native.Cloak(_hwnd, false);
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
        EndCtrlHold();
        Native.Cloak(_hwnd, true);
        foreach (var flyout in Menus) flyout.Hide();
        Query.CloseMenu();
        _dialog?.Hide();
        if (returnFocus) ReturnFocus();

        // Start fresh next time; done now, while cloaked (still rendering), so the next open shows it finished.
        if (Query.Text.Length > 0) Query.Text = "";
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
    private IEnumerable<(ResultItem Row, double Score)> SearchSettings(string query)
    {
        if (_settings is null || query.Trim().Length < SettingsQueryMinLength) return [];
        var now = DateTime.Now;
        return _settings.Search(query, MaxSettings, id => App.Usage.Bonus(id, now))
            .Where(h => !(h.Entry.Kind == SettingKind.ControlPanel && _appNames.Contains(h.Entry.Name)))
            .Where(h => _settingRows.ContainsKey(h.Entry.Id))
            .Select(h => (_settingRows[h.Entry.Id].Row, h.Score));
    }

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
        var query = Query.Text;
        var available = _entries.Where(IsAvailable).ToList();
        if (string.IsNullOrWhiteSpace(query))
        {
            Show(Ranking.Rank(query, available, App.Usage, DateTime.Now).Select(e => _items[e.Id]).ToList(), query);
            return;
        }

        // Apps and commands, then Settings: sorting is stable, so an app keeps its place above a setting that scores the same.
        var apps = Ranking.Score(query, available, App.Usage, DateTime.Now).Select(m => (Row: _items[m.Entry.Id], m.Score))
            .Concat(SearchSettings(query))
            .OrderByDescending(m => m.Score)
            .ToList();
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
        // Sorting is stable: an app and a file that score the same keep the app first. Rows that come in after the
        // list was drawn don't take the selection from a row you'd moved it to.
        var capEmails = emails.Count > 0;
        void ShowFound()
        {
            var top = capEmails ? apps.Concat(found).Select(m => m.Score).DefaultIfEmpty(double.MaxValue).Max() : double.MaxValue;
            var rows = apps.Concat(found).Concat(emails.Select(m => (m.Row, Score: Math.Min(m.Score, top))));
            Show(rows.OrderByDescending(m => m.Score).Select(m => m.Row).ToList(), query, keepSelection: shown);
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
                }
                found.AddRange(await files);
                if (cancel.IsCancellationRequested) return;
            }
            if (mail is not null)
            {
                // The index takes longer than files: what's found so far shows meanwhile, with the last emails.
                if (!mail.IsCompleted) ShowFound();
                var hits = await mail;
                if (cancel.IsCancellationRequested) return;
                _lastMail = (query, hits);
                // Coming in after the list was drawn, these go no higher than the top row that isn't an email, so
                // Enter still opens what you saw there.
                emails = hits.Select(h => (Row: MailRow(h, query), h.Score)).ToList();
                capEmails |= shown;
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

    /// <summary>Finds files, then has their icons ready (they nearly always are already), so rows show them from the start.</summary>
    private static async Task<List<(ResultItem Row, double Score)>> FileRows(FileSearch files, string query, CancellationToken cancel)
    {
        var hits = await files.Search(query, MaxFiles, cancel);
        cancel.ThrowIfCancellationRequested();
        await Task.WhenAll(
            FileIcons.Ensure(hits.Select(h => FileIconKey.For(h.Path, h.Attributes))),
            FileThumbnails.Ensure(hits.Select(h => (h.Path, h.Attributes))));
        return hits.Select(h => (FileRow(files, h), h.Score)).ToList();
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
    private static async Task<List<MailHit>> MailHits(string query, CancellationToken cancel)
    {
        var search = MailSearch.Search(query, MaxMail, cancel);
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
    /// of a dead end.
    /// </summary>
    private void Show(List<ResultItem> rows, string query, bool keepSelection = false)
    {
        var selected = keepSelection && Results.SelectedIndex > 0 ? Results.SelectedItem as ResultItem : null;
        if (rows.Count == 0 && HasApps && WebSearchRow(query) is { } web) rows = [web];
        Results.ItemsSource = rows;
        if (rows.Count > 0) Results.SelectedIndex = selected is not null && rows.IndexOf(selected) is >= 0 and var at ? at : 0;
        NoResults.Visibility = rows.Count == 0 && query.Trim().Length > 0 && HasApps ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
        UpdateCtrlAction();
        IgnorePointerUntilItMoves();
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

    /// <summary>The footer's notice, when something needs saying: a problem with the shortcut, or the first read of Start.</summary>
    private void UpdateFooter()
    {
        NoticeText.Text = _notice.Length > 0 ? _notice : HasApps ? "" : "Reading apps…";
        NoticeText.Visibility = NoticeText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>What Ctrl+Enter does for a row, if it does something other than Enter (see <see cref="Open"/>); else null.</summary>
    private static string? CtrlAction(ResultItem item) => item.Entry.Kind switch
    {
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
                if (Query.Text.Length > 0) Query.Text = "";
                else HideLauncher();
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
        if (item.Entry.Kind is EntryKind.File or EntryKind.Folder)
        {
            // Enter opens it; Ctrl+Enter opens the folder it's in, with it selected.
            App.RecordLaunch(item.Id);
            HideLauncher();
            var path = item.Id;
            Run(() => (newWindow ? FileSearch.Reveal(path) : FileSearch.Open(path)).GetAwaiter().GetResult());
            return;
        }

        if (item.Entry.Kind == EntryKind.Mail)
        {
            // Not counted for ranking: an email is rarely opened twice, and they'd fill the usage book.
            HideLauncher();
            var entryId = item.Id[MailPrefix.Length..];
            Run(() => MailSearch.Open(entryId).GetAwaiter().GetResult());
            return;
        }

        if (item.Entry.Kind == EntryKind.Setting)
        {
            if (!_settingRows.TryGetValue(item.Id, out var setting)) return;
            App.RecordLaunch(item.Id);
            HideLauncher();
            Run(() => WindowsSettings.Open(setting.Entry));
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
        Run(() => AppIndex.Launch(item.Id));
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

    private async Task LoadAccount()
    {
        try
        {
            if (await Account.Load(PictureDips) is not { } account) return;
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
