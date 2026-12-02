using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Launcher;

/// <summary>An icon's pixels as the shell draws it: BGRA, straight alpha, rows top to bottom.</summary>
internal sealed record IconPixels(int Width, int Height, byte[] Bgra);

/// <summary>
/// Reads icons from the shell, as Start and File Explorer draw them, and keeps them in a cache on disk. Call the
/// readers on an STA thread (a <see cref="ShellThread"/>): they go through COM.
/// </summary>
internal static class ShellIcons
{
    public const int Size = 64;
    private static readonly TimeSpan CacheMaxAge = TimeSpan.FromDays(7);

    /// <summary>The icon of whatever the shell can parse <paramref name="path"/> as: a file, a folder, or an app in shell:AppsFolder.</summary>
    public static IconPixels? Read(string path) => Read(path, context: null);

    /// <summary>
    /// The icon every file of a kind shares, by its <see cref="FileIconKey"/>: a type (".pdf", or "." for files with
    /// no extension) or <see cref="FileIconKey.Folder"/>. No file is needed, so none is touched, downloaded or
    /// waited on: the shell is handed a made-up "simple" item, a name and attributes in a bind context
    /// (STR_FILE_SYS_BIND_DATA) that it takes instead of asking the disk, and picks the icon by them as it would for
    /// a real one.
    /// </summary>
    public static unsafe IconPixels? ReadKind(string key)
    {
        PInvoke.CreateBindCtx(0, out var context).ThrowOnFailure();
        try
        {
            var folder = key == FileIconKey.Folder;
            fixed (char* bindData = PInvoke.STR_FILE_SYS_BIND_DATA)
                context.RegisterObjectParam(bindData, new FindData(folder ? FileAttributes.Directory : FileAttributes.Normal));
            // Under a folder that doesn't exist, so nothing about a real one (a desktop.ini) can colour the answer.
            var name = folder ? "Folder" : key == "." ? "File" : "File" + key;
            return Read(Path.Combine(KindRoot, name), context);
        }
        finally
        {
            Marshal.ReleaseComObject(context);
        }
    }

    private static readonly string KindRoot =
        Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "Launcher icon kinds");

    /// <summary>What a simple item's bind data says the item is: its attributes, and nothing else.</summary>
    [ComVisible(true)]
    private sealed unsafe class FindData(FileAttributes attributes) : IFileSystemBindData
    {
        private WIN32_FIND_DATAW _data = new() { dwFileAttributes = (uint)attributes };

        public void SetFindData(WIN32_FIND_DATAW* pfd) => _data = *pfd;

        public void GetFindData(WIN32_FIND_DATAW* pfd) => *pfd = _data;
    }

    /// <summary>
    /// An icon kept in a program's resources, by where the registry says it is ("C:\Windows\System32\imageres.dll,-100":
    /// the file, then the icon's index, or its ID if negative). Null if there's no such icon.
    /// </summary>
    public static IconPixels? ReadResource(string location)
    {
        var comma = location.LastIndexOf(',');
        if (comma < 0 || !int.TryParse(location[(comma + 1)..], out var index)) return null;
        var file = Environment.ExpandEnvironmentVariables(location[..comma].Trim().Trim('"'));
        if (PInvoke.SHDefExtractIcon(file, index, 0, out HICON icon, out HICON small, (uint)(16 << 16 | Size)).Failed || icon.IsNull) return null;
        PInvoke.DestroyIcon(small);
        try
        {
            if (!PInvoke.GetIconInfo(icon, out var info)) return null;
            try
            {
                return info.hbmColor.IsNull ? null : Pixels(info.hbmColor);
            }
            finally
            {
                if (!info.hbmColor.IsNull) PInvoke.DeleteObject(info.hbmColor);
                if (!info.hbmMask.IsNull) PInvoke.DeleteObject(info.hbmMask);
            }
        }
        finally
        {
            PInvoke.DestroyIcon(icon);
        }
    }

    /// <summary>The icon of a shell item in hand, for one whose path the shell can't parse back (Control Panel's tasks).</summary>
    public static IconPixels? Read(IShellItem item) => item is IShellItemImageFactory factory ? Read(factory) : null;

    /// <summary>
    /// The thumbnail File Explorer shows for a file (a picture of what's in it), or null if it has none. With
    /// <paramref name="cacheOnly"/>, only one Windows already has in its thumbnail cache, so the file isn't opened
    /// (nor, if it's kept online only, downloaded).
    /// </summary>
    public static IconPixels? ReadThumbnail(string path, bool cacheOnly)
    {
        PInvoke.SHCreateItemFromParsingName(path, null, out IShellItemImageFactory factory).ThrowOnFailure();
        try
        {
            var flags = SIIGBF.SIIGBF_BIGGERSIZEOK | SIIGBF.SIIGBF_THUMBNAILONLY | (cacheOnly ? SIIGBF.SIIGBF_INCACHEONLY : 0);
            return Read(factory, flags);
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static IconPixels? Read(IShellItemImageFactory factory, SIIGBF flags = SIIGBF.SIIGBF_BIGGERSIZEOK | SIIGBF.SIIGBF_ICONONLY)
    {
        if (factory.GetImage(new SIZE(Size, Size), flags, out var bitmap).Failed || bitmap.IsNull)
            return null;
        try
        {
            return Pixels(bitmap);
        }
        finally
        {
            PInvoke.DeleteObject(bitmap);
        }
    }

    private static IconPixels? Read(string path, IBindCtx? context)
    {
        PInvoke.SHCreateItemFromParsingName(path, context, out IShellItemImageFactory factory).ThrowOnFailure();
        try
        {
            return Read(factory);
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static unsafe IconPixels? Pixels(HBITMAP bitmap)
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

        return new IconPixels(width, height, pixels);
    }

    /// <summary>Where an icon is cached, by its key: a hash, so any key (a path, an app id) makes a file name.</summary>
    public static string CachePath(string folder, string key) =>
        Path.Combine(folder, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key.ToLowerInvariant()))) + ".bgra");

    /// <summary>The cached pixels (width, height, then BGRA, uncompressed so there's nothing to decode) and whether they're recent.</summary>
    public static (IconPixels? Pixels, bool Fresh) ReadCache(string file)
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
            return (new IconPixels(width, height, bytes[8..]), DateTime.UtcNow - info.LastWriteTimeUtc < CacheMaxAge);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, false);
        }
    }

    /// <summary>Whether the icon is cached, and recently enough not to need reading again.</summary>
    public static bool IsCacheFresh(string file)
    {
        var written = File.GetLastWriteTimeUtc(file); // A year 1601 date if there's no such file.
        return DateTime.UtcNow - written < CacheMaxAge;
    }

    public static void WriteCache(string file, IconPixels pixels)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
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
}
