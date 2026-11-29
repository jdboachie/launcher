using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;

namespace Launcher;

/// <summary>Each app's icon as Start shows it, read on shell threads and cached on disk in %LOCALAPPDATA%\Launcher\icons.</summary>
internal static class AppIcons
{
    private const int Size = 64;
    private static readonly TimeSpan CacheMaxAge = TimeSpan.FromDays(7);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    // Reading an icon from the shell takes ~50ms; three threads get through a first run's list three times as fast.
    private static readonly ShellThread[] Workers = [new("App icons 1"), new("App icons 2"), new("App icons 3")];
    private static int _next;

    private static string CacheFolder => Path.Combine(App.DataFolder, "icons");

    /// <summary>
    /// Fills <paramref name="item"/>'s icon: from the cache on disk at once if it's there, and from the shell
    /// if it isn't or is over a week old. Call on the UI thread; the bitmap is made there.
    /// </summary>
    public static async void Fill(ResultItem item)
    {
        try
        {
            var file = CachePath(item.Id);
            var (cached, fresh) = await Task.Run(() => ReadCache(file));
            if (cached is not null) item.Icon = ToBitmap(cached);
            if (fresh) return;

            var pixels = await ExtractOn(Workers[(uint)Interlocked.Increment(ref _next) % Workers.Length], item.Id, file);
            if (pixels is null)
            {
                // The shell sometimes fails an icon while other threads are reading theirs; try once more, later, on one thread.
                await Task.Delay(RetryDelay);
                pixels = await ExtractOn(Workers[0], item.Id, file);
            }
            if (pixels is not null && (cached is null || !cached.Bgra.AsSpan().SequenceEqual(pixels.Bgra))) item.Icon = ToBitmap(pixels);
        }
        catch (Exception e) when (e is COMException or ArgumentException or IOException or UnauthorizedAccessException)
        {
        }
    }

    private static Task<Pixels?> ExtractOn(ShellThread worker, string id, string file) => worker.Run(() =>
    {
        try
        {
            var read = Extract(AppIndex.ShellPath(id));
            if (read is not null) WriteCache(file, read);
            return read;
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
    private static WriteableBitmap ToBitmap(Pixels pixels)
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

    private sealed record Pixels(int Width, int Height, byte[] Bgra);

    private static string CachePath(string id) =>
        Path.Combine(CacheFolder, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(id.ToLowerInvariant()))) + ".bgra");

    /// <summary>The cached pixels (width, height, then BGRA, uncompressed so there's nothing to decode) and whether they're recent.</summary>
    private static (Pixels? Pixels, bool Fresh) ReadCache(string file)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists) return (null, false);
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 8) return (null, false);
            var width = BitConverter.ToInt32(bytes, 0);
            var height = BitConverter.ToInt32(bytes, 4);
            if (width <= 0 || height <= 0 || bytes.Length != 8 + width * height * 4) return (null, false);
            return (new Pixels(width, height, bytes[8..]), DateTime.UtcNow - info.LastWriteTimeUtc < CacheMaxAge);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, false);
        }
    }

    private static void WriteCache(string file, Pixels pixels)
    {
        try
        {
            Directory.CreateDirectory(CacheFolder);
            var bytes = new byte[8 + pixels.Bgra.Length];
            BitConverter.TryWriteBytes(bytes.AsSpan(0), pixels.Width);
            BitConverter.TryWriteBytes(bytes.AsSpan(4), pixels.Height);
            pixels.Bgra.CopyTo(bytes, 8);
            var temporary = file + ".tmp";
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static Pixels? Extract(string path)
    {
        PInvoke.SHCreateItemFromParsingName(path, null, out IShellItemImageFactory factory).ThrowOnFailure();
        try
        {
            if (factory.GetImage(new SIZE(Size, Size), SIIGBF.SIIGBF_BIGGERSIZEOK | SIIGBF.SIIGBF_ICONONLY, out var bitmap).Failed || bitmap.IsNull)
                return null;
            try
            {
                return Read(bitmap);
            }
            finally
            {
                PInvoke.DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static unsafe Pixels? Read(HBITMAP bitmap)
    {
        BITMAP info;
        if (PInvoke.GetObject(bitmap, sizeof(BITMAP), &info) == 0) return null;
        var width = info.bmWidth;
        var height = Math.Abs(info.bmHeight);
        // Top-down (negative height), 32 bits a pixel: the rows come out in order, as BGRA.
        var header = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
            },
        };
        var pixels = new byte[width * height * 4];
        var dc = PInvoke.GetDC(HWND.Null);
        try
        {
            fixed (byte* bits = pixels)
                if (PInvoke.GetDIBits(dc, bitmap, 0, (uint)height, bits, &header, DIB_USAGE.DIB_RGB_COLORS) == 0) return null;
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, dc);
        }

        // Icons without an alpha channel come back fully transparent; make them opaque.
        var hasAlpha = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] == 0) continue;
            hasAlpha = true;
            break;
        }
        if (!hasAlpha)
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;

        return new Pixels(width, height, pixels);
    }
}
