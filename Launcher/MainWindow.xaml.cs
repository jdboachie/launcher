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

namespace Launcher;

public sealed partial class MainWindow : Window
{
    private const int WidthDips = 680;
    private const int HeightDips = 476;
    private const int PageRows = 8;

    /// <summary>Files are searched from this many letters typed: one letter is in most names.</summary>
    private const int FileQueryMinLength = 2;

    /// <summary>At most this many files in the results.</summary>
    private const int MaxFiles = 20;

    /// <summary>
    /// How long the results wait for files before showing without them. Files nearly always come in well under
    /// this, and the list is drawn once, with them; on a very large index the apps show first and files follow.
    /// </summary>
    private static readonly TimeSpan FileWait = TimeSpan.FromMilliseconds(30);

    /// <summary>The account picture's largest size: 40 in the account menu (the footer's is 32).</summary>
    private const int PictureDips = 40;

    private const string QuitId = "launcher:quit";
    private const string StartupId = "launcher:startup";
    private const string SettingsId = "launcher:settings";
    private const string LockId = "power:lock";
    private const string SleepId = "power:sleep";
    private const string HibernateId = "power:hibernate";
    private const string ShutDownId = "power:shutdown";

    private readonly HWND _hwnd;
    private readonly Dictionary<string, ResultItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AppEntry> _entries = [];
    private readonly ResultItem _startupCommand;
    private readonly RunningApps _runningApps;
    private RunningSnapshot _running = RunningSnapshot.None;
    private CancellationTokenSource? _fileSearch;
    private bool _quitting;
    private bool _open;
    private bool _rendered;
    private HWND _previous;
    private string _notice = "";
    private ContentDialog? _dialog;
    private bool _canSleep;
    private bool _canHibernate;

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
        foreach (var gone in _items.Keys.Where(id => !keep.Contains(id)).ToList()) _items.Remove(gone);
        _runningApps.SetApps(new AppWindowMatcher(_entries));

        Refresh();

        // Icons load in the order the empty search lists them, so the first rows fill first.
        var order = Ranking.Rank("", _entries, App.Usage, DateTime.Now);
        var position = order.Select((e, i) => (e.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.OrdinalIgnoreCase);
        foreach (var item in added.OrderBy(i => position.GetValueOrDefault(i.Id, int.MaxValue))) AppIcons.Fill(item);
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
        if (changed) UpdateFooter();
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
    /// Shows what matches the search. Apps and commands are ranked here at once; files are searched off this thread
    /// and ranked among them by the same scores. A newer keystroke cancels a search still running.
    /// </summary>
    private async void Refresh()
    {
        _fileSearch?.Cancel();
        _fileSearch = null;
        var query = Query.Text;
        var available = _entries.Where(IsAvailable).ToList();
        if (string.IsNullOrWhiteSpace(query))
        {
            Show(Ranking.Rank(query, available, App.Usage, DateTime.Now).Select(e => _items[e.Id]).ToList(), query);
            return;
        }

        var apps = Ranking.Score(query, available, App.Usage, DateTime.Now).Select(m => (Row: _items[m.Entry.Id], m.Score)).ToList();
        if (App.Files is not { } files || query.Trim().Length < FileQueryMinLength)
        {
            Show(apps.Select(m => m.Row).ToList(), query);
            return;
        }

        var cancel = new CancellationTokenSource();
        _fileSearch = cancel;
        var search = SearchWithIcons(files, query, cancel.Token);
        try
        {
            if (await Task.WhenAny(search, Task.Delay(FileWait)) != search)
            {
                if (cancel.IsCancellationRequested) return;
                Show(apps.Select(m => m.Row).ToList(), query);
            }
            var hits = await search;
            if (cancel.IsCancellationRequested) return;
            var rows = hits.Select(h => (Row: FileRow(files, h), h.Score));
            // Sorting is stable: an app and a file that score the same keep the app first.
            Show(apps.Concat(rows).OrderByDescending(m => m.Score).Select(m => m.Row).ToList(), query);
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
    private static async Task<List<FileHit>> SearchWithIcons(FileSearch files, string query, CancellationToken cancel)
    {
        var hits = await files.Search(query, MaxFiles, cancel);
        cancel.ThrowIfCancellationRequested();
        await FileIcons.Ensure(hits.Select(h => FileIconKey.For(h.Path, h.Attributes)));
        return hits;
    }

    private void Show(List<ResultItem> rows, string query)
    {
        Results.ItemsSource = rows;
        if (rows.Count > 0) Results.SelectedIndex = 0;
        NoResults.Visibility = rows.Count == 0 && query.Trim().Length > 0 && HasApps ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
    }

    /// <summary>
    /// A file's row, with the icon File Explorer shows for it. It's read before the row is made; a plain file or
    /// folder glyph stands in only if reading it took too long, until it's done.
    /// </summary>
    private static ResultItem FileRow(FileSearch files, FileHit hit)
    {
        var row = new ResultItem(
            new AppEntry(hit.Path, hit.Name, hit.IsFolder ? EntryKind.Folder : EntryKind.File),
            hit.IsFolder ? "\uE8B7" : "\uE8A5",
            files.Location(hit.Path));
        var key = FileIconKey.For(hit.Path, hit.Attributes);
        if (FileIcons.TryGet(key) is { } icon) row.Icon = icon;
        else FileIcons.FillWhenRead(row, key);
        return row;
    }

    /// <summary>The footer only has words when something needs saying: a problem with the shortcut, or the first read of Start.</summary>
    private void UpdateFooter()
    {
        NoticeText.Text = _notice.Length > 0 ? _notice : HasApps ? "" : "Reading apps…";
        NoticeText.Visibility = NoticeText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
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
        UpdateFooter();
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

    private void UpdateStartupCommand() => _startupCommand.Detail = App.Settings.StartWithWindows ? "On" : "Off";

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
