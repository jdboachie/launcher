using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Com;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Shell;

namespace Launcher;

/// <summary>
/// Finds files and folders by name, as fast as apps: their names are held in memory (<see cref="FileIndex"/>), so a
/// search never waits on the disk. The index comes from the cache on disk at start, is read afresh from the folders
/// in the background, and then follows changes as Windows reports them (ReadDirectoryChangesW, via
/// FileSystemWatcher), so new files turn up within moments. All of that work happens on one thread, in order, at
/// background I/O priority, so it never competes with what you're doing.
/// </summary>
internal sealed class FileSearch : IDisposable
{
    /// <summary>The watchers report changes as they happen; reading the folders again this often catches anything they missed.</summary>
    private static readonly TimeSpan CrawlMaxAge = TimeSpan.FromHours(1);

    /// <summary>Changes are written to the cache this long after the first, a batch at a time.</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(30);

    /// <summary>The most a watcher can be given: past 64 KB, watching fails on network folders.</summary>
    private const int WatchBufferBytes = 64 * 1024;

    private static readonly ShellThread Opener = new("Open files");

    private readonly FileScope _scope;
    private readonly string _cachePath;
    private readonly BlockingCollection<Action> _work = new();
    private readonly Thread _thread;
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Timer _saveTimer;
    private volatile FileIndex _index = new();
    /// <summary>Microsoft 365 changes its list as others edit and share, which nothing reports: Home is read again this often, on opening.</summary>
    private static readonly TimeSpan HomeMaxAge = TimeSpan.FromMinutes(5);

    // Office's recent documents and Microsoft 365's (from Home), merged, and by where they are, for their rows.
    private volatile IReadOnlyList<RecentDocument> _recent = [];
    private volatile IReadOnlyDictionary<string, RecentDocument> _recentByTarget = new Dictionary<string, RecentDocument>();
    private volatile IReadOnlyList<CloudSite> _sites = [];
    private FileSystemWatcher? _recentWatcher;
    private int _recentQueued;
    // Only touched on the index thread.
    private List<RecentDocument> _officeRecent = [];
    private List<RecentDocument> _homeRecent = [];
    private DateTime _homeReadAt = DateTime.MinValue;
    private DateTime _crawledAt = DateTime.MinValue;
    private bool _crawlQueued;
    private int _dirty;

    public FileSearch(FileSearchSettings settings, string cachePath)
    {
        _scope = new FileScope(settings);
        _cachePath = cachePath;
        _saveTimer = new Timer(_ => Post(SaveIfDirty));
        _thread = new Thread(Work) { IsBackground = true, Name = "File index", Priority = ThreadPriority.BelowNormal };
        _thread.Start();

        Post(() =>
        {
            _index = FileIndex.Load(_cachePath);
            PrepareIcons();
        });
        // Watching starts before the crawl, so changes made while it runs are applied after it, not lost.
        Post(Watch);
        Post(QueueCrawl);
        Post(WatchRecent);
        Post(LoadRecent);
        Post(LoadHome);
    }

    /// <summary>How many files and folders are indexed.</summary>
    public int Count => _index.Count;

    /// <summary>
    /// Searches the index and the recent documents (Office's and Microsoft 365's), off the UI thread;
    /// <paramref name="cancel"/> stops a search a newer keystroke has made pointless.
    /// </summary>
    public Task<List<FileHit>> Search(string query, int limit, CancellationToken cancel)
    {
        var index = _index;
        var recent = _recent;
        var now = DateTime.Now;
        return Task.Run(() =>
        {
            double Bonus(string path) => App.Usage.Bonus(path, now);
            var hits = index.Search(query, limit, now, Bonus, cancel);
            var more = OfficeRecent.Search(recent, query, now, Bonus);
            if (more.Count == 0) return hits;
            var seen = hits.Select(h => h.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return hits.Concat(more.Where(h => seen.Add(h.Path)))
                .OrderByDescending(h => h.Score)
                .ThenBy(h => h.Name.Length)
                .Take(limit)
                .ToList();
        }, cancel);
    }

    /// <summary>The documents opened most lately (Office's and Microsoft 365's), newest first.</summary>
    public List<FileHit> Recent(int limit) => OfficeRecent.Newest(_recent, limit);

    /// <summary>
    /// Where a file is, for the second line of its row (see <see cref="FileLocation"/>). A document in the cloud is in
    /// the place Microsoft 365 names, if Home listed it, and on a SharePoint site named by its title, if Home listed
    /// anything from that site under it.
    /// </summary>
    public FileLocation Location(string path) =>
        FileLocation.Of(path, Home, OneDrives, _scope.Roots, _recentByTarget.GetValueOrDefault(path)?.Where, _sites);

    /// <summary>What happened to a document in the cloud lately, as Home says ("Amos edited this"); null if nothing's known.</summary>
    public string? Activity(string path) => _recentByTarget.GetValueOrDefault(path)?.Activity;

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>OneDrive's folders on this PC, as OneDrive tells Windows: work or school, and personal.</summary>
    private static readonly string[] OneDrives = new[] { "OneDriveCommercial", "OneDriveConsumer", "OneDrive" }
        .Select(Environment.GetEnvironmentVariable)
        .OfType<string>()
        .Where(p => p.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>Called each time the launcher opens: reads the folders again if it's been a while.</summary>
    public void RefreshIfStale() => Post(() =>
    {
        if (DateTime.UtcNow - _crawledAt > CrawlMaxAge) QueueCrawl();
        if (DateTime.UtcNow - _homeReadAt > HomeMaxAge) LoadHome();
    });

    /// <summary>
    /// Opens a file or folder in the app Windows has for it. A document in the cloud opens in its Office desktop
    /// app, as from Office's recent list, or in the browser if there's none for it.
    /// </summary>
    public static Task Open(string path) => Opener.Run(() =>
    {
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        if (OfficeRecent.IsWeb(path) && OfficeRecent.DesktopUri(path) is { } desktop)
        {
            try
            {
                Start(desktop);
                return true;
            }
            catch (Win32Exception)
            {
                // Office isn't installed (nothing handles its URIs): the browser, then.
            }
        }
        Start(path);
        return true;
    });

    private static void Start(string target)
    {
        using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    /// <summary>
    /// Opens the folder a file is in, with the file selected, as File Explorer's "Open file location" does; for a
    /// document in the cloud, its folder in the browser.
    /// </summary>
    public static unsafe Task Reveal(string path) => Opener.Run(() =>
    {
        if (OfficeRecent.IsWeb(path))
        {
            PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
            Start(OfficeRecent.ParentUrl(path));
            return true;
        }
        PInvoke.SHParseDisplayName(path, null, out var item, 0, out _).ThrowOnFailure();
        try
        {
            PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
            PInvoke.SHOpenFolderAndSelectItems(item, 0, null, 0).ThrowOnFailure();
        }
        finally
        {
            PInvoke.ILFree(item);
        }
        return true;
    });

    public void Dispose()
    {
        _saveTimer.Dispose();
        Post(() =>
        {
            foreach (var watcher in _watchers.Values) watcher.Dispose();
            _watchers.Clear();
            _recentWatcher?.Dispose();
            SaveIfDirty();
        });
        _work.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(2));
    }

    private void Work()
    {
        // Background mode lowers this thread's disk and memory priority too, not only its CPU priority.
        PInvoke.SetThreadPriority(PInvoke.GetCurrentThread(), THREAD_PRIORITY.THREAD_MODE_BACKGROUND_BEGIN);
        foreach (var job in _work.GetConsumingEnumerable())
        {
            try
            {
                job();
            }
            catch (Exception e)
            {
                App.Log(e);
            }
        }
    }

    private void Post(Action job)
    {
        try
        {
            _work.Add(job);
        }
        catch (InvalidOperationException)
        {
            // Shutting down.
        }
    }

    // ---- Reading the folders ----

    private void QueueCrawl()
    {
        if (_crawlQueued) return;
        _crawlQueued = true;
        Post(Crawl);
    }

    private void Crawl()
    {
        _crawlQueued = false;
        var builder = new FileIndexBuilder();
        foreach (var root in _scope.Roots) Walk(root, builder);
        _index.Replace(builder);
        PrepareIcons();
        _crawledAt = DateTime.UtcNow;
        Interlocked.Exchange(ref _dirty, 0);
        Save();
    }

    /// <summary>Adds everything in <paramref name="folder"/> (not the folder itself), skipping what the scope leaves out.</summary>
    private void Walk(string folder, FileIndexBuilder builder)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            // Hidden and system files and folders: desktop.ini, the profile's own NTUSER files, junctions like "My Documents".
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        var entries = new FileSystemEnumerable<bool>(folder, (ref FileSystemEntry entry) =>
        {
            builder.Add(entry.Directory, entry.FileName.ToString(), entry.IsDirectory, entry.LastWriteTimeUtc.UtcDateTime, entry.Attributes);
            return true;
        }, options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory || !_scope.SkipsFolder(entry.FileName, entry.Attributes),
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !_scope.SkipsFolder(entry.FileName, entry.Attributes) && !IsLink(ref entry),
        };
        try
        {
            foreach (var _ in entries) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The folder itself is gone or can't be read.
        }
    }

    /// <summary>
    /// A symbolic link or junction to a folder, which could lead outside the folders searched or back into them.
    /// OneDrive's online-only folders are reparse points too, but not links, so they're still searched.
    /// </summary>
    private static bool IsLink(ref FileSystemEntry entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) != 0 && new DirectoryInfo(entry.ToFullPath()).LinkTarget is not null;

    // ---- Following changes ----

    /// <summary>
    /// Each root is watched on its own, and each folder in it separately with everything below it, so the busiest
    /// folders left out (AppData, in the user folder) never fill a watcher's buffer with changes that don't count.
    /// </summary>
    private void Watch()
    {
        foreach (var root in _scope.Roots)
        {
            if (!Directory.Exists(root)) continue;
            AddWatcher(root, subfolders: false);
            foreach (var folder in new DirectoryInfo(root).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true }))
                if (!_scope.SkipsFolder(folder.Name, folder.Attributes) && folder.LinkTarget is null)
                    AddWatcher(folder.FullName, subfolders: true);
        }
    }

    private void AddWatcher(string folder, bool subfolders)
    {
        if (_watchers.ContainsKey(folder)) return;
        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = subfolders,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                InternalBufferSize = WatchBufferBytes,
            };
            watcher.Created += (_, e) => Post(() => Created(e.FullPath));
            watcher.Deleted += (_, e) => Post(() => Deleted(e.FullPath));
            watcher.Renamed += (_, e) => Post(() => Renamed(e.OldFullPath, e.FullPath));
            // Too many changes at once to report: the docs' answer is to read the folders again.
            watcher.Error += (_, _) => Post(QueueCrawl);
            watcher.EnableRaisingEvents = true;
            _watchers[folder] = watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
        }
    }

    private void RemoveWatcher(string folder)
    {
        if (!_watchers.Remove(folder, out var watcher)) return;
        watcher.Dispose();
    }

    private bool IsRootLevel(string path) =>
        _scope.Roots.Contains(Path.GetDirectoryName(path) ?? "", StringComparer.OrdinalIgnoreCase);

    private void Created(string path)
    {
        if (_scope.SkipsPath(path)) return;
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (!info.Exists || (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) return;
        if (info is DirectoryInfo folder)
        {
            if (_scope.SkipsFolder(folder.Name, folder.Attributes)) return;
            // A folder moved in arrives as one change, with everything in it: read what's inside.
            _index.Remove(path);
            _index.Add(path, isFolder: true, folder.LastWriteTimeUtc, folder.Attributes);
            if (folder.LinkTarget is null)
            {
                var builder = new FileIndexBuilder();
                Walk(path, builder);
                _index.Merge(builder);
                PrepareIcons();
                if (IsRootLevel(path)) AddWatcher(path, subfolders: true);
            }
        }
        else
        {
            _index.Add(path, isFolder: false, info.LastWriteTimeUtc, info.Attributes);
            FileIcons.Prepare([FileIconKey.For(path, info.Attributes)]);
        }
        Changed();
    }

    private void Deleted(string path)
    {
        _index.Remove(path);
        RemoveWatcher(path);
        Changed();
    }

    private void Renamed(string oldPath, string newPath)
    {
        var wasIn = !_scope.SkipsPath(oldPath) && !_scope.SkipsFolder(Path.GetFileName(oldPath), 0);
        var isIn = !_scope.SkipsPath(newPath) && !_scope.SkipsFolder(Path.GetFileName(newPath), 0);
        if (!isIn)
        {
            Deleted(oldPath);
            return;
        }
        if (!wasIn)
        {
            Created(newPath);
            return;
        }
        FileSystemInfo info = Directory.Exists(newPath) ? new DirectoryInfo(newPath) : new FileInfo(newPath);
        if (!info.Exists)
        {
            Deleted(oldPath); // Gone again already.
            return;
        }
        _index.Rename(oldPath, newPath, info is DirectoryInfo, info.LastWriteTimeUtc, info.Attributes);
        FileIcons.Prepare([FileIconKey.For(newPath, info.Attributes)]);
        if (_watchers.ContainsKey(oldPath))
        {
            RemoveWatcher(oldPath);
            AddWatcher(newPath, subfolders: true);
        }
        Changed();
    }

    /// <summary>Has every icon the index's files show read ahead (see <see cref="FileIcons"/>), so none is waited for when they're searched.</summary>
    private void PrepareIcons() => FileIcons.Prepare(_index.IconKeys(FileIcons.MaxOwnPrepared));

    // ---- Office's recent documents ----

    /// <summary>Office adds or touches a shortcut in its Recent folder as it opens a document: read the list again then.</summary>
    private void WatchRecent()
    {
        if (!Directory.Exists(OfficeRecent.Folder)) return;
        try
        {
            var watcher = new FileSystemWatcher(OfficeRecent.Folder)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            };
            FileSystemEventHandler changed = (_, _) => QueueLoadRecent();
            watcher.Created += changed;
            watcher.Changed += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (_, _) => QueueLoadRecent();
            watcher.Error += (_, _) => QueueLoadRecent();
            watcher.EnableRaisingEvents = true;
            _recentWatcher = watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>One opening touches several files at once; they're read once, after all of them.</summary>
    private void QueueLoadRecent()
    {
        if (Interlocked.Exchange(ref _recentQueued, 1) == 0) Post(LoadRecent);
    }

    /// <summary>
    /// Reads Office's recent list. A document on disk is left to the index if it's in the folders searched (it's
    /// there already); the list adds documents in the cloud and on disk elsewhere (another drive, a network share).
    /// </summary>
    private void LoadRecent()
    {
        Interlocked.Exchange(ref _recentQueued, 0);
        var documents = new List<RecentDocument>();
        try
        {
            foreach (var file in new DirectoryInfo(OfficeRecent.Folder).EnumerateFiles())
            {
                RecentDocument? document;
                try
                {
                    document = file.Extension.ToLowerInvariant() switch
                    {
                        ".url" => OfficeRecent.FromInternetShortcut(File.ReadAllText(file.FullName), file.LastWriteTimeUtc),
                        ".lnk" => FromShortcut(file.FullName, file.LastWriteTimeUtc),
                        _ => null,
                    };
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    continue; // Office is still writing it; it'll say when it's done.
                }
                if (document is null) continue;
                if (!OfficeRecent.IsWeb(document.Target) && _scope.RootOf(document.Target) is not null && !_scope.SkipsPath(document.Target))
                    continue;
                documents.Add(document);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // No Office, or its folder can't be read: no recent documents.
        }
        _officeRecent = documents;
        PublishRecent();
    }

    /// <summary>
    /// Reads Microsoft 365's documents from Home (see <see cref="ExplorerHome"/>), on a shell thread; they join
    /// Office's list on this one.
    /// </summary>
    private void LoadHome()
    {
        _homeReadAt = DateTime.UtcNow;
        ExplorerHome.Read().ContinueWith(read =>
        {
            if (read.IsCompletedSuccessfully) Post(() =>
            {
                _homeRecent = read.Result;
                PublishRecent();
            });
        }, TaskScheduler.Default);
    }

    /// <summary>Office's list and Home's, each document once, for searches and their rows; their icons are read ahead.</summary>
    private void PublishRecent()
    {
        var documents = OfficeRecent.Merge(_homeRecent, _officeRecent);
        _recentByTarget = documents.ToDictionary(d => d.Target, StringComparer.OrdinalIgnoreCase);
        _sites = documents.Where(d => d.Site is not null)
            .GroupBy(d => d.Site!, StringComparer.OrdinalIgnoreCase)
            .Select(site => new CloudSite(site.Key, site.Select(d => CloudSite.TitleFrom(d.Where)).FirstOrDefault(t => t is not null)))
            .ToList();
        _recent = documents;
        FileIcons.Prepare(documents.Select(d => FileIconKey.For(d.Target, d.Attributes)).Distinct().ToList());
    }

    /// <summary>
    /// Where a shortcut leads, as it recorded it: the path, and whether it's a folder. The shortcut is only read,
    /// not resolved, so the target (on a share that's offline, say) is never waited on.
    /// </summary>
    private static unsafe RecentDocument? FromShortcut(string file, DateTime opened)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(file, STGM.STGM_READ);
            Span<char> path = stackalloc char[1024];
            WIN32_FIND_DATAW found;
            fixed (char* buffer = path)
                link.GetPath(buffer, path.Length, &found, (uint)SLGP_FLAGS.SLGP_RAWPATH);
            var target = path[..path.IndexOf('\0')].ToString();
            if (target.Length == 0) return null;
            target = Environment.ExpandEnvironmentVariables(target);
            var isFolder = (found.dwFileAttributes & (uint)FileAttributes.Directory) != 0;
            return new RecentDocument(Path.GetFileName(Path.TrimEndingDirectorySeparator(target)), target, isFolder, opened);
        }
        catch (Exception e) when (e is COMException or ArgumentException or IOException)
        {
            return null;
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    // ---- The cache on disk ----

    private void Changed()
    {
        if (Interlocked.Exchange(ref _dirty, 1) == 0) _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
    }

    private void SaveIfDirty()
    {
        if (Interlocked.Exchange(ref _dirty, 0) == 1) Save();
    }

    private void Save()
    {
        try
        {
            _index.Save(_cachePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
    }
}
