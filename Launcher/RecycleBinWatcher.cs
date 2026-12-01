using System.Security.Principal;

namespace Launcher;

/// <summary>
/// Says when the Recycle Bin changes, so its icon (empty or full) can be read again then, not each time the launcher
/// opens. It watches the bin's folders on this PC's fixed drives (see <see cref="RecycleBin.Folders"/>): every change
/// is a file there, whether made by File Explorer, emptying the bin, restoring, or another program. The shell's own
/// change notifications don't cover the last of these. A burst of changes (emptying a bin of hundreds) is said once,
/// when it's settled.
/// </summary>
internal sealed class RecycleBinWatcher : IDisposable
{
    /// <summary>How long changes have to stop before they're said.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Timer _settled;

    /// <param name="changed">Called, on a pool thread, once changes have settled.</param>
    public RecycleBinWatcher(Action changed)
    {
        _settled = new Timer(_ => changed());
        if (WindowsIdentity.GetCurrent().User?.Value is not { } sid) return;
        var roots = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName);
        foreach (var folder in RecycleBin.Folders(roots, sid))
        {
            // A drive nothing's been deleted from has no bin folder yet; one made later goes unwatched until restart.
            if (!Directory.Exists(folder)) continue;
            try
            {
                var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                watcher.Created += (_, _) => Changed();
                watcher.Deleted += (_, _) => Changed();
                watcher.Renamed += (_, _) => Changed();
                // Too many changes at once to list them: something changed all the same.
                watcher.Error += (_, _) => Changed();
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                App.Log(e);
            }
        }
    }

    private void Changed() => _settled.Change(Settle, Timeout.InfiniteTimeSpan);

    public void Dispose()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
        _settled.Dispose();
    }
}
