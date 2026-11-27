using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;

namespace Launcher;

public sealed partial class MainWindow : Window
{
    private const int WidthDips = 680;
    private const int HeightDips = 476;
    private const int PageRows = 8;

    private const string QuitId = "launcher:quit";
    private const string StartupId = "launcher:startup";
    private const string SettingsId = "launcher:settings";

    private readonly IntPtr _hwnd;
    private readonly Dictionary<string, ResultItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AppEntry> _entries = [];
    private readonly ResultItem _startupCommand;
    private bool _quitting;
    private bool _warming;
    private string _notice = "";

    public MainWindow()
    {
        InitializeComponent();
        Title = "Launcher";
        _hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);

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
            if (e.WindowActivationState == WindowActivationState.Deactivated && !_warming) HideLauncher();
        };

        AddCommand(new AppEntry(QuitId, "Quit Launcher", EntryKind.Command), "");
        AddCommand(new AppEntry(SettingsId, "Open Launcher Settings", EntryKind.Command), "");
        _startupCommand = AddCommand(new AppEntry(StartupId, "Start Launcher with Windows", EntryKind.Command), "");
        UpdateStartupCommand();
        Refresh();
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
        if (AppWindow.IsVisible && !_warming) HideLauncher();
        else ShowLauncher();
    }

    public void ShowLauncher()
    {
        _warming = false;
        var scale = Native.ScaleAtCursor(out var cursor);
        var work = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).WorkArea;
        var place = Placement.Place(new Box(work.X, work.Y, work.Width, work.Height), Px(WidthDips), Px(HeightDips));
        var rect = new RectInt32(place.X, place.Y, place.Width, place.Height);

        AppWindow.MoveAndResize(rect);
        AppWindow.Show(activateWindow: true);
        // Moving onto a monitor with another scale can resize the window once it's shown; put it back.
        if (AppWindow.Size.Width != rect.Width || AppWindow.Size.Height != rect.Height) AppWindow.MoveAndResize(rect);
        Native.BringToFront(_hwnd);
        Query.Focus(FocusState.Programmatic);
        App.RefreshAppsIfStale();

        int Px(int dips) => (int)Math.Round(dips * scale);
    }

    /// <summary>
    /// Shows the window once off-screen and hides it, so XAML has laid out and rendered everything
    /// before the first real open, which is then instant.
    /// </summary>
    public void WarmUp()
    {
        _warming = true;
        AppWindow.MoveAndResize(new RectInt32(-32000, -32000, WidthDips, HeightDips));
        AppWindow.Show(activateWindow: false);
        Root.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!_warming) return;
            _warming = false;
            AppWindow.Hide();
        });
    }

    public void HideLauncher()
    {
        if (AppWindow.IsVisible) AppWindow.Hide();
        // Start fresh next time; done now, while hidden, so the next open shows no stale frame.
        if (Query.Text.Length > 0) Query.Text = "";
        else Refresh();
    }

    public void Quit()
    {
        _quitting = true;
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

        Refresh();

        // Icons load in the order the empty search lists them, so the first rows fill first.
        var order = Ranking.Rank("", _entries, App.Usage, DateTime.Now);
        var position = order.Select((e, i) => (e.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.OrdinalIgnoreCase);
        foreach (var item in added.OrderBy(i => position.GetValueOrDefault(i.Id, int.MaxValue))) AppIcons.Fill(item);
    }

    private ResultItem AddCommand(AppEntry entry, string glyph)
    {
        var item = new ResultItem(entry, glyph);
        _items[entry.Id] = item;
        _entries.Add(entry);
        return item;
    }

    private void Refresh()
    {
        var ranked = Ranking.Rank(Query.Text, _entries, App.Usage, DateTime.Now);
        var rows = ranked.Select(e => _items[e.Id]).ToList();
        Results.ItemsSource = rows;
        if (rows.Count > 0) Results.SelectedIndex = 0;
        NoResults.Visibility = rows.Count == 0 && Query.Text.Trim().Length > 0 && HasApps ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        var selected = Results.SelectedItem as ResultItem;
        ActionHint.Visibility = selected is null ? Visibility.Collapsed : Visibility.Visible;
        ActionLabel.Text = selected?.Entry.Kind == EntryKind.Command ? "Run Command" : "Open Application";
        Status.Text = _notice.Length > 0 ? _notice
            : HasApps ? $"{_entries.Count(e => e.Kind == EntryKind.App)} apps"
            : "Reading apps…";
    }

    private bool HasApps => _entries.Any(e => e.Kind == EntryKind.App);

    private void Query_TextChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void Query_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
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
                if (Results.SelectedItem is ResultItem item) Open(item);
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
        if (e.ClickedItem is ResultItem item) Open(item);
    }

    private void Open(ResultItem item)
    {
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
                HideLauncher();
                Run(OpenSettingsFile);
                return;
        }

        HideLauncher();
        App.RecordLaunch(item.Id);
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
}
