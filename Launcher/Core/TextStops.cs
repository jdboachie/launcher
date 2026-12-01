using System.Globalization;

namespace Launcher;

/// <summary>
/// Where a caret can stand in a text, and where keys move it: by character, never splitting what the eye sees as
/// one (an emoji, a letter and its accent), and by word.
/// </summary>
public static class TextStops
{
    /// <summary>Where the caret can go: before each user-perceived character, and the end.</summary>
    public static int[] Of(string text)
    {
        var starts = StringInfo.ParseCombiningCharacters(text);
        var stops = new int[starts.Length + 1];
        starts.CopyTo(stops, 0);
        stops[^1] = text.Length;
        return stops;
    }

    /// <summary>The stop before <paramref name="i"/> (Left), or the first.</summary>
    public static int Previous(int[] stops, int i)
    {
        var k = Array.BinarySearch(stops, i);
        if (k < 0) k = ~k;
        return stops[Math.Max(0, k - 1)];
    }

    /// <summary>The stop after <paramref name="i"/> (Right), or the last.</summary>
    public static int Next(int[] stops, int i)
    {
        var k = Array.BinarySearch(stops, i);
        k = k < 0 ? ~k : k + 1;
        return stops[Math.Min(stops.Length - 1, k)];
    }

    // Spaces, word characters (letters, digits, underscores), and punctuation: each run of one is a word.
    private static int Kind(char c) => char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) || c == '_' ? 1 : 2;

    /// <summary>Ctrl+Right: past the rest of this word (or run of punctuation) and the spaces after it.</summary>
    public static int NextWord(string text, int i)
    {
        if (i >= text.Length) return text.Length;
        var kind = Kind(text[i]);
        if (kind != 0) while (i < text.Length && Kind(text[i]) == kind) i++;
        while (i < text.Length && Kind(text[i]) == 0) i++;
        return i;
    }

    /// <summary>Ctrl+Left: back over spaces, then to the start of the word before them.</summary>
    public static int PreviousWord(string text, int i)
    {
        i = Math.Min(i, text.Length);
        while (i > 0 && Kind(text[i - 1]) == 0) i--;
        if (i == 0) return 0;
        var kind = Kind(text[i - 1]);
        while (i > 0 && Kind(text[i - 1]) == kind) i--;
        return i;
    }

    /// <summary>The word at <paramref name="i"/> (or the last, past the end), as a double-click selects it.</summary>
    public static (int Start, int End) WordAround(string text, int i)
    {
        if (text.Length == 0) return (0, 0);
        var at = Math.Min(i, text.Length - 1);
        var kind = Kind(text[at]);
        int start = at, end = at;
        while (start > 0 && Kind(text[start - 1]) == kind) start--;
        while (end < text.Length && Kind(text[end]) == kind) end++;
        return (start, end);
    }
}

/// <summary>
/// A text's caret stops (<see cref="TextStops.Of"/>) and how far along the line each one was drawn: measured
/// together, so a stop is never looked up in another text's places.
/// </summary>
public sealed class MeasuredStops
{
    private readonly int[] _stops;
    private readonly double[] _x;

    public MeasuredStops(int[] stops, double[] x)
    {
        if (stops.Length != x.Length) throw new ArgumentException("A place for each stop.", nameof(x));
        if (stops.Length == 0) throw new ArgumentException("A text has at least one stop.", nameof(stops));
        _stops = stops;
        _x = x;
    }

    /// <summary>Nothing measured yet: an empty text's one stop, at the start.</summary>
    public static MeasuredStops None { get; } = new([0], [0]);

    /// <summary>How wide the text is: where its end is.</summary>
    public double Width => _x[^1];

    /// <summary>Where a caret at <paramref name="caret"/> is drawn: at its stop, or the last one before it.</summary>
    public double XOf(int caret)
    {
        var k = Array.BinarySearch(_stops, caret);
        if (k < 0) k = ~k - 1;
        return _x[Math.Clamp(k, 0, _x.Length - 1)];
    }

    /// <summary>The stop nearest to <paramref name="x"/>, as a click places the caret.</summary>
    public int Nearest(double x)
    {
        var best = 0;
        for (var k = 1; k < _stops.Length; k++)
            if (Math.Abs(_x[k] - x) < Math.Abs(_x[best] - x)) best = k;
        return _stops[best];
    }
}
