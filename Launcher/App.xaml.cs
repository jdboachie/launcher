using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Launcher;

public partial class App : Application
{
    private static readonly object Gate = new();
    private static readonly TimeSpan IndexMaxAge = TimeSpan.FromMinutes(1);

    /// <summary>Settings and Control Panel change only with updates and installs; an hour-old read is fine.</summary>
    private static readonly TimeSpan SettingsMaxAge = TimeSpan.FromHours(1);

    private static MainWindow? _window;
    private static DispatcherQueue? _queue;
    private static HotKey? _hotKey;
    private static bool _indexing;
    private static DateTime _indexedAt;
    private static bool _readingSettings;
    private static DateTime _settingsReadAt;

    internal static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Launcher");

    internal static string SettingsPath => Path.Combine(DataFolder, "settings.json");

    private static string UsagePath => Path.Combine(DataFolder, "usage.json");

    private static string RecentPath => Path.Combine(DataFolder, "recent.json");

    private static string AppListPath => Path.Combine(DataFolder, "apps.json");

    private static string SettingsCatalogPath => Path.Combine(DataFolder, "windows-settings.json");

    internal static AppSettings Settings { get; } = SettingsFile.Load(SettingsPath);

    internal static UsageBook Usage { get; } = UsageBook.Load(UsagePath);

    /// <summary>What was searched for and picked lately, to lead the list when nothing's typed.</summary>
    internal static RecentPicks Recent { get; } = RecentPicks.Load(RecentPath);

    /// <summary>File search, or null if it's turned off in settings.</summary>
    internal static FileSearch? Files { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log(e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow();
        var queue = DispatcherQueue.GetForCurrentThread();
        lock (Gate)
        {
            _window = window;
            _queue = queue;
        }

        // Last run's list first, so the launcher is useful at once; then a fresh read in the background.
        if (AppListFile.Load(AppListPath) is { Count: > 0 } known) window.SetApps(known);
        RefreshApps();
        RefreshSettings();

        var hotKeyReady = false;
        if (!Shortcut.TryParse(Settings.Hotkey, out var shortcut))
        {
            window.Notice = $"\"{Settings.Hotkey}\" isn't a shortcut. Fix \"Hotkey\" in settings.json.";
        }
        else
        {
            _hotKey = new HotKey(shortcut, () => queue.TryEnqueue(window.Toggle),
                Settings.TakeOverWinR ? () => queue.TryEnqueue(window.ShowRun) : null);
            hotKeyReady = _hotKey.Start();
            if (!hotKeyReady)
                window.Notice = shortcut.IsWinKey
                    ? "Couldn't watch the Windows key. Change \"Hotkey\" in settings.json."
                    : $"{Settings.Hotkey} is taken by another app. Change \"Hotkey\" in settings.json.";
        }

        Task.Run(() => StartWithWindows.Apply(Settings.StartWithWindows));
        if (Settings.FileSearch.Enabled) Files = new FileSearch(Settings.FileSearch, Path.Combine(DataFolder, "files.bin"));

        if (Program.StartedInBackground && hotKeyReady) window.WarmUp();
        else window.ShowLauncher();
    }

    /// <summary>Reads the Start menu's apps again if the list is over a minute old. Called each time the launcher opens.</summary>
    internal static void RefreshAppsIfStale()
    {
        if (DateTime.UtcNow - _indexedAt > IndexMaxAge) RefreshApps();
    }

    /// <summary>Reads Settings and Control Panel again if the last read is over an hour old. Called each time the launcher opens.</summary>
    internal static void RefreshSettingsIfStale()
    {
        if (DateTime.UtcNow - _settingsReadAt > SettingsMaxAge) RefreshSettings();
    }

    private static async void RefreshSettings()
    {
        if (_readingSettings) return;
        _readingSettings = true;
        try
        {
            var entries = await WindowsSettings.Load(SettingsCatalogPath);
            _settingsReadAt = DateTime.UtcNow;
            _window?.SetSettings(entries);
        }
        catch (Exception e)
        {
            Log(e);
        }
        finally
        {
            _readingSettings = false;
        }
    }

    private static async void RefreshApps()
    {
        if (_indexing) return;
        _indexing = true;
        try
        {
            var apps = await AppIndex.Load();
            _indexedAt = DateTime.UtcNow;
            _window?.SetApps(apps);
            _ = Task.Run(() =>
            {
                try
                {
                    AppListFile.Save(AppListPath, apps);
                }
                catch (Exception e)
                {
                    Log(e);
                }
            });
        }
        catch (Exception e)
        {
            Log(e);
        }
        finally
        {
            _indexing = false;
        }
    }

    internal static void OnRedirected()
    {
        lock (Gate)
        {
            if (_window is { } window && _queue is { } queue) queue.TryEnqueue(window.ShowLauncher);
        }
    }

    internal static void RecordLaunch(string id)
    {
        Usage.Record(id, DateTime.Now);
        Task.Run(() =>
        {
            try
            {
                lock (Gate) Usage.Save(UsagePath);
            }
            catch (Exception e)
            {
                Log(e);
            }
        });
    }

    /// <summary>Notes <paramref name="entry"/> picked after typing <paramref name="query"/> (see <see cref="RecentPicks"/>), and saves the list.</summary>
    internal static void RecordPick(string query, AppEntry entry)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        Recent.Record(query, entry, DateTime.Now);
        Task.Run(() =>
        {
            try
            {
                lock (Gate) Recent.Save(RecentPath);
            }
            catch (Exception e)
            {
                Log(e);
            }
        });
    }

    internal static void SetStartWithWindows(bool enabled)
    {
        Settings.StartWithWindows = enabled;
        try
        {
            SettingsFile.Save(SettingsPath, Settings);
        }
        catch (Exception e)
        {
            Log(e);
        }
        Task.Run(() => StartWithWindows.Apply(enabled));
    }

    internal static void Quit()
    {
        _hotKey?.Dispose();
        Files?.Dispose();
        _window?.Quit();
        Current.Exit();
    }

    internal static void Log(Exception? error)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.AppendAllText(Path.Combine(DataFolder, "crash.log"),
                $"{DateTime.Now:O}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
