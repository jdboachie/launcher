using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Launcher;

/// <summary>
/// Apps' icons, as Start shows them, and Control Panel's, read on shell threads and cached on disk in
/// %LOCALAPPDATA%\Launcher\icons. Files' are in <see cref="FileIcons"/>.
/// </summary>
internal static class AppIcons
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    // Reading an icon from the shell takes ~50ms; three threads get through a first run's list three times as fast.
    private static readonly ShellThread[] Workers = [new("App icons 1"), new("App icons 2"), new("App icons 3")];
    private static int _next;

    private static string CacheFolder => Path.Combine(App.DataFolder, "icons");

    /// <summary>Fills an app's icon (see <see cref="Load"/>).</summary>
    public static void Fill(ResultItem item) => Load(item.Id, AppIndex.ShellPath(item.Id), bitmap => item.Icon = bitmap);

    /// <summary>
    /// Reads an icon kept in a program's resources (<paramref name="location"/>, as the registry gives one:
    /// "imageres.dll,-100") and hands it to <paramref name="show"/>, cached as an app's is.
    /// </summary>
    public static void LoadResource(string location, Action<WriteableBitmap> show) =>
        Load(location, () => ShellIcons.ReadResource(location), show);

    /// <summary>Where the icon kept under <paramref name="key"/> is cached.</summary>
    public static string CacheFile(string key) => ShellIcons.CachePath(CacheFolder, key);

    /// <summary>
    /// Fills a row's icon from the cache alone, for an item whose icon was read when it was listed: Control Panel's,
    /// as some of them can't be found again by their path.
    /// </summary>
    public static async void FillCached(ResultItem item)
    {
        var (cached, _) = await Task.Run(() => ShellIcons.ReadCache(CacheFile(item.Id)));
        if (cached is not null) item.Icon = ToBitmap(cached);
    }

    /// <summary>
    /// Reads the icon the shell shows for <paramref name="shellPath"/> and hands it to <paramref name="show"/>: from
    /// the cache on disk (by <paramref name="key"/>) at once if it's there, and from the shell if it isn't or is over
    /// a week old. Call on the UI thread; the bitmap is made there.
    /// </summary>
    private static void Load(string key, string shellPath, Action<WriteableBitmap> show) =>
        Load(key, () => ShellIcons.Read(shellPath), show);

    private static async void Load(string key, Func<IconPixels?> read, Action<WriteableBitmap> show)
    {
        try
        {
            var file = ShellIcons.CachePath(CacheFolder, key);
            var (cached, fresh) = await Task.Run(() => ShellIcons.ReadCache(file));
            if (cached is not null) show(ToBitmap(cached));
            if (fresh) return;

            var pixels = await ExtractOn(Workers[(uint)Interlocked.Increment(ref _next) % Workers.Length], read, file);
            if (pixels is null)
            {
                // The shell sometimes fails an icon while other threads are reading theirs; try once more, later, on one thread.
                await Task.Delay(RetryDelay);
                pixels = await ExtractOn(Workers[0], read, file);
            }
            if (pixels is not null && (cached is null || !cached.Bgra.AsSpan().SequenceEqual(pixels.Bgra))) show(ToBitmap(pixels));
        }
        catch (Exception e) when (e is COMException or ArgumentException or IOException or UnauthorizedAccessException)
        {
        }
    }

    private static Task<IconPixels?> ExtractOn(ShellThread worker, Func<IconPixels?> read, string file) => worker.Run(() =>
    {
        try
        {
            var pixels = read();
            if (pixels is not null) ShellIcons.WriteCache(file, pixels);
            return pixels;
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return null;
        }
    });

    /// <summary>
    /// The shell hands icons over with straight alpha, but WriteableBitmap takes premultiplied: without this,
    /// soft edges (bright colour, little alpha) draw as a light fringe around the icon.
    /// </summary>
    public static WriteableBitmap ToBitmap(IconPixels pixels)
    {
        var bgra = (byte[])pixels.Bgra.Clone();
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var alpha = bgra[i + 3];
            if (alpha == 255) continue;
            bgra[i] = (byte)((bgra[i] * alpha + 127) / 255);
            bgra[i + 1] = (byte)((bgra[i + 1] * alpha + 127) / 255);
            bgra[i + 2] = (byte)((bgra[i + 2] * alpha + 127) / 255);
        }
        var bitmap = new WriteableBitmap(pixels.Width, pixels.Height);
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(bgra);
        bitmap.Invalidate();
        return bitmap;
    }
}
