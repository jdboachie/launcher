using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Launcher;

/// <summary>
/// Glyphs from an icon font that isn't installed, drawn as coverage masks for <see cref="Tint"/> to colour. XAML
/// only draws installed fonts and the app's own, and the Settings app keeps some of its icons in a font of its own
/// (SettingsIcons.ttf), which XAML won't load from where Windows keeps it. GDI will, for this process alone
/// (AddFontResourceEx with FR_PRIVATE), so the glyphs are drawn with it.
/// </summary>
internal static class GlyphIcons
{
    /// <summary>The mask's width and height: as the shell's icons (<see cref="ShellIcons.Size"/>), drawn in the same 28px slot.</summary>
    public const int Size = ShellIcons.Size;

    /// <summary>The glyph's size in the mask: 20px of the 28px slot, as a <see cref="Microsoft.UI.Xaml.Controls.FontIcon"/> draws in the rows.</summary>
    private const int EmSize = Size * 20 / 28;

    private static readonly ShellThread Worker = new("Glyph icons", ThreadPriority.BelowNormal);
    private static readonly HashSet<string> LoadedFonts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The glyph's coverage, <see cref="Size"/> square, a byte a pixel (0 none, 255 full), from the font file named
    /// "path#family"; null if it can't be drawn.
    /// </summary>
    public static Task<byte[]?> Render(string font, string glyph) => Worker.Run(() => Draw(font, glyph));

    private static unsafe byte[]? Draw(string font, string glyph)
    {
        var hash = font.LastIndexOf('#');
        if (hash <= 0) return null;
        var (file, family) = (font[..hash], font[(hash + 1)..]);
        if (!LoadedFonts.Contains(file))
        {
            if (PInvoke.AddFontResourceEx(file, FONT_RESOURCE_CHARACTERISTICS.FR_PRIVATE) == 0) return null;
            LoadedFonts.Add(file);
        }

        var dc = PInvoke.CreateCompatibleDC(HDC.Null);
        var header = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = Size,
                biHeight = -Size, // top-down
                biPlanes = 1,
                biBitCount = 32,
            },
        };
        void* bits;
        var bitmap = PInvoke.CreateDIBSection(dc, &header, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        // Grayscale antialiasing: ClearType would colour the edges, and only the coverage is wanted.
        var description = new LOGFONTW
        {
            lfHeight = -EmSize,
            lfWeight = 400,
            lfCharSet = FONT_CHARSET.DEFAULT_CHARSET,
            lfOutPrecision = FONT_OUTPUT_PRECISION.OUT_TT_ONLY_PRECIS,
            lfQuality = FONT_QUALITY.ANTIALIASED_QUALITY,
        };
        family.AsSpan(0, Math.Min(family.Length, 31)).CopyTo(description.lfFaceName.AsSpan());
        var typeface = PInvoke.CreateFontIndirect(&description);
        try
        {
            if (bitmap.IsNull || typeface.IsNull) return null;
            PInvoke.SelectObject(dc, bitmap);
            PInvoke.SelectObject(dc, typeface);
            PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
            PInvoke.SetTextColor(dc, new COLORREF(0x00FFFFFF));
            var area = new RECT(0, 0, Size, Size);
            fixed (char* text = glyph)
                PInvoke.DrawText(dc, text, glyph.Length, &area,
                    DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX);
            PInvoke.GdiFlush();

            // White on black: any colour channel is the coverage.
            var pixels = new ReadOnlySpan<byte>(bits, Size * Size * 4);
            var mask = new byte[Size * Size];
            for (var i = 0; i < mask.Length; i++) mask[i] = pixels[i * 4 + 1];
            return mask.AsSpan().ContainsAnyExcept((byte)0) ? mask : null;
        }
        finally
        {
            if (!typeface.IsNull) PInvoke.DeleteObject(typeface);
            if (!bitmap.IsNull) PInvoke.DeleteObject(bitmap);
            PInvoke.DeleteDC(dc);
        }
    }

    /// <summary>The mask in <paramref name="color"/>, as an icon's pixels (straight alpha, as the shell's are).</summary>
    public static IconPixels Tint(byte[] mask, Windows.UI.Color color)
    {
        var bgra = new byte[mask.Length * 4];
        for (var i = 0; i < mask.Length; i++)
        {
            bgra[i * 4] = color.B;
            bgra[i * 4 + 1] = color.G;
            bgra[i * 4 + 2] = color.R;
            bgra[i * 4 + 3] = (byte)(color.A * mask[i] / 255);
        }
        return new IconPixels(Size, Size, bgra);
    }
}
