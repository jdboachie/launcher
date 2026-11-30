using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Win32;
using Windows.Win32.UI.Shell.Common;

namespace Launcher;

/// <summary>
/// Pictures of what's in image and video files, shown in place of their icon with the icon as a badge, as Spotlight
/// shows a file. Only images and videos: at a row's 28 pixels a picture or a frame is still recognisable, while a
/// document's page is a near-blank sheet that tells less than its type's icon.
/// <para>
/// Windows keeps a cache of the thumbnails File Explorer has shown, so most are read from it in a millisecond or
/// two, and a search waits a moment for them. One that isn't cached is made from the file in the background and
/// shown when it's ready, except for a file kept online only, which would have to be downloaded.
/// </para>
/// </summary>
internal static class FileThumbnails
{
    /// <summary>The most a search waits for its thumbnails. Read from Windows' cache, each takes a millisecond or two.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(60);

    /// <summary>How many thumbnails' bitmaps are kept; past that, they're made again from the pixels.</summary>
    private const int MaxBitmaps = 200;

    private static readonly ShellThread CacheReader = new("Thumbnails (cached)");
    private static readonly ShellThread Maker = new("Thumbnails", ThreadPriority.BelowNormal);

    // Pixels by path, or null for a file with no thumbnail. Read this session. UI thread only.
    private static readonly Dictionary<string, IconPixels?> Known = new(StringComparer.OrdinalIgnoreCase);
    // Reads a search is waiting on. UI thread only.
    private static readonly Dictionary<string, Task> Reading = new(StringComparer.OrdinalIgnoreCase);
    // Bitmaps made from them. UI thread only.
    private static readonly Dictionary<string, WriteableBitmap> Bitmaps = new(StringComparer.OrdinalIgnoreCase);
    // Whether a type is an image's or a video's, by extension. Any thread.
    private static readonly ConcurrentDictionary<string, bool> Visual = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the file at <paramref name="path"/> is one to show a thumbnail for: an image or a video on this PC or in its cloud folders.</summary>
    public static bool Wants(string path, FileAttributes attributes) =>
        (attributes & FileAttributes.Directory) == 0
        && Path.IsPathFullyQualified(path)
        && Visual.GetOrAdd(Path.GetExtension(path), IsImageOrVideo);

    /// <summary>Whether Windows takes the type for an image or a video (its "perceived type"), as File Explorer does.</summary>
    private static unsafe bool IsImageOrVideo(string extension)
    {
        if (extension.Length == 0) return false;
        var found = PInvoke.AssocGetPerceivedType(extension, out var type, out _, out var name).Succeeded;
        // The type's name ("image"), which it allocates; not needed.
        if (name.Value is not null) Marshal.FreeCoTaskMem((nint)name.Value);
        return found && type is PERCEIVED.PERCEIVED_TYPE_IMAGE or PERCEIVED.PERCEIVED_TYPE_VIDEO;
    }

    /// <summary>
    /// Reads the thumbnails of those <paramref name="files"/> that want one and haven't been read, and completes when
    /// they're read or after <see cref="Patience"/>. Call on the UI thread.
    /// </summary>
    public static Task Ensure(IEnumerable<(string Path, FileAttributes Attributes)> files)
    {
        var reads = new List<Task>();
        foreach (var (path, attributes) in files)
        {
            if (!Wants(path, attributes) || Known.ContainsKey(path)) continue;
            if (!Reading.TryGetValue(path, out var read)) Reading[path] = read = Read(path, attributes);
            reads.Add(read);
        }
        return reads.Count == 0 ? Task.CompletedTask : Task.WhenAny(Task.WhenAll(reads), Task.Delay(Patience));
    }

    private static async Task Read(string path, FileAttributes attributes)
    {
        try
        {
            var pixels = await CacheReader.Run(() => Thumbnail(path, cacheOnly: true));
            if (pixels is null && !FileIconKey.IsOnlineOnly(attributes))
                pixels = await Maker.Run(() => Thumbnail(path, cacheOnly: false));
            Known[path] = pixels;
        }
        finally
        {
            Reading.Remove(path);
        }
    }

    private static IconPixels? Thumbnail(string path, bool cacheOnly)
    {
        try
        {
            return ShellIcons.ReadThumbnail(path, cacheOnly);
        }
        catch (Exception e) when (e is COMException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The thumbnail for <paramref name="path"/> if it's been read and there is one; on the UI thread, where the bitmap is made.</summary>
    public static WriteableBitmap? TryGet(string path)
    {
        if (!Known.TryGetValue(path, out var pixels) || pixels is null) return null;
        if (Bitmaps.TryGetValue(path, out var made)) return made;
        if (Bitmaps.Count >= MaxBitmaps) Bitmaps.Clear();
        return Bitmaps[path] = AppIcons.ToBitmap(pixels);
    }

    /// <summary>Gives <paramref name="row"/> its thumbnail once a read <see cref="Ensure"/> stopped waiting for is done.</summary>
    public static async void FillWhenRead(ResultItem row, string path)
    {
        if (Reading.TryGetValue(path, out var read)) await read;
        if (TryGet(path) is { } thumbnail) row.Thumbnail = thumbnail;
    }
}
