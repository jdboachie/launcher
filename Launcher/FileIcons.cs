using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Launcher;

/// <summary>
/// File and folder icons, ready before they're needed, so a file's row has its icon the moment it's made. When the
/// index loads, every kind of file in it (one icon per type, one for folders) is read into memory, from the cache
/// on disk or, without touching any file, from the shell; and the programs, shortcuts and customised folders with
/// icons of their own are read into the cache, newest first. A search waits briefly for any its results still lack.
/// </summary>
internal static class FileIcons
{
    /// <summary>How many icons of their own are kept ready in the cache, newest first. Older ones are read when they're found.</summary>
    public const int MaxOwnPrepared = 500;

    /// <summary>The most a search waits for its icons. Reading one takes a few milliseconds from the cache, ~20 from the shell.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(250);

    private static readonly ShellThread Preparer = new("File icons", ThreadPriority.BelowNormal);
    private static readonly ShellThread Fetcher = new("File icons (searched for)");

    // Pixels by key, for every icon read this session. Any thread.
    private static readonly ConcurrentDictionary<string, IconPixels> Ready = new(StringComparer.OrdinalIgnoreCase);
    // Reads a search is waiting on. UI thread only.
    private static readonly Dictionary<string, Task> Fetching = new(StringComparer.OrdinalIgnoreCase);
    // Bitmaps made from them, and from which pixels (an icon read again replaces its pixels). UI thread only.
    private static readonly Dictionary<string, (IconPixels Pixels, WriteableBitmap Bitmap)> Bitmaps = new(StringComparer.OrdinalIgnoreCase);

    private static string CacheFolder => Path.Combine(App.DataFolder, "icons");

    /// <summary>The icon for <paramref name="key"/> if it's been read; on the UI thread, where the bitmap is made.</summary>
    public static WriteableBitmap? TryGet(string key)
    {
        if (!Ready.TryGetValue(key, out var pixels)) return null;
        if (Bitmaps.TryGetValue(key, out var made) && made.Pixels == pixels) return made.Bitmap;
        var bitmap = AppIcons.ToBitmap(pixels);
        Bitmaps[key] = (pixels, bitmap);
        return bitmap;
    }

    /// <summary>
    /// Reads the icons for <paramref name="keys"/> that aren't ready, ahead of the queue the index's are prepared
    /// on, and completes when they are or after <see cref="Patience"/>. Call on the UI thread.
    /// </summary>
    public static Task Ensure(IEnumerable<string> keys)
    {
        var reads = new List<Task>();
        foreach (var key in keys)
        {
            if (Ready.ContainsKey(key)) continue;
            if (!Fetching.TryGetValue(key, out var read))
            {
                Fetching[key] = read = Fetch(key);
                if (read.IsCompleted) Fetching.Remove(key);
            }
            reads.Add(read);
        }
        return reads.Count == 0 ? Task.CompletedTask : Task.WhenAny(Task.WhenAll(reads), Task.Delay(Patience));
    }

    private static async Task Fetch(string key)
    {
        try
        {
            await Fetcher.Run(() => Load(key, keep: true));
        }
        finally
        {
            Fetching.Remove(key);
        }
    }

    /// <summary>
    /// Reads <paramref name="key"/>'s icon from the shell again, past both caches, for an icon that's changed (the
    /// Recycle Bin's, as it fills or empties). True if it was read; then <see cref="TryGet"/> gives the new one.
    /// </summary>
    public static Task<bool> Reload(string key) => Fetcher.Run(() =>
    {
        if (Read(key) is not { } pixels) return false;
        ShellIcons.WriteCache(CachePath(key), pixels);
        Ready[key] = pixels;
        return true;
    });

    /// <summary>Gives <paramref name="row"/> its icon once a read <see cref="Ensure"/> stopped waiting for is done.</summary>
    public static async void FillWhenRead(ResultItem row, string key)
    {
        if (Fetching.TryGetValue(key, out var read)) await read;
        if (TryGet(key) is { } icon) row.Icon = icon;
    }

    /// <summary>
    /// Gets the icons for <paramref name="keys"/> ready in the background, in order: kinds into memory, icons of
    /// their own into the cache on disk (they're many, and each is only shown now and then).
    /// </summary>
    public static void Prepare(IReadOnlyList<string> keys) => Preparer.Run(() =>
    {
        foreach (var key in keys)
        {
            if (Ready.ContainsKey(key)) continue;
            var kind = FileIconKey.IsKind(key);
            if (!kind && ShellIcons.IsCacheFresh(CachePath(key))) continue;
            Load(key, keep: kind);
        }
        return true;
    });

    /// <summary>
    /// The icon for <paramref name="key"/>: from the cache, or the shell if it isn't cached; kept in memory if
    /// <paramref name="keep"/>. One cached over a week ago is used, and read again in the background in case it's changed.
    /// </summary>
    private static IconPixels? Load(string key, bool keep)
    {
        if (Ready.TryGetValue(key, out var ready)) return ready;
        var file = CachePath(key);
        var (pixels, fresh) = ShellIcons.ReadCache(file);
        if (pixels is null)
        {
            pixels = Read(key);
            if (pixels is not null) ShellIcons.WriteCache(file, pixels);
            // A file or folder whose own icon can't be read (it's gone, or the shell can't draw it) shows its kind's.
            else if (!FileIconKey.IsKind(key)) pixels = Load(KindOf(key), keep: true);
            if (pixels is null) return null;
        }
        else if (!fresh)
        {
            Preparer.Run(() =>
            {
                if (Read(key) is not { } again) return false;
                ShellIcons.WriteCache(file, again);
                if (Ready.ContainsKey(key)) Ready[key] = again;
                return true;
            });
        }
        if (keep) Ready[key] = pixels;
        return pixels;
    }

    /// <summary>
    /// Reads an icon from the shell: a kind's by a made-up item, so no file is touched; a path's from the file or
    /// folder. The shell sometimes fails an icon while another thread reads one, so a failure is tried once more.
    /// </summary>
    private static IconPixels? Read(string key)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (FileIconKey.IsKind(key)) return ShellIcons.ReadKind(key);
                if (ShellIcons.Read(key) is { } own) return own;
            }
            catch (Exception e) when (e is COMException or ArgumentException or IOException or UnauthorizedAccessException)
            {
            }
        }
        return null;
    }

    private static string KindOf(string path) =>
        Directory.Exists(path) ? FileIconKey.Folder : FileIconKey.Kind(Path.GetFileName(path.AsSpan()), 0);

    private static string CachePath(string key) => ShellIcons.CachePath(CacheFolder, "file:" + key);
}
