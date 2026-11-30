namespace Launcher;

/// <summary>
/// How well typed words match a file name, on <see cref="Matcher"/>'s scale so files and apps rank together.
/// A name matches when every word appears in it; then, best first: the name (without its extension) is the query,
/// starts with it, a word in it starts with it, every word starts a word in order ("annual rep" → "2024 Annual
/// Report.pdf"), or it's only somewhere inside. One letter typed alone matches only names that start with it. No
/// letters-in-order matching: across many thousands of names it finds more noise than files. Allocates nothing; it
/// runs once per candidate name.
/// </summary>
public static class FileMatch
{
    /// <summary>Scores <paramref name="name"/> for the typed words, in any case.</summary>
    public static double Score(string[] tokens, string name) =>
        Score(Array.ConvertAll(tokens, t => t.ToLowerInvariant()), name, name.ToLowerInvariant());

    /// <summary>
    /// Scores <paramref name="name"/>, given it lowercased (<paramref name="lower"/>) and the typed words lowercased:
    /// comparisons are then plain ordinal ones, the fastest kind. The name itself is only read for capitals, which
    /// start words too ("PowerShell").
    /// </summary>
    public static double Score(string[] lowerTokens, ReadOnlySpan<char> name, ReadOnlySpan<char> lower)
    {
        foreach (var token in lowerTokens)
            if (!lower.Contains(token, StringComparison.Ordinal)) return 0;

        if (lowerTokens.Length == 1)
        {
            var q = lowerTokens[0].AsSpan();
            var stem = Path.GetFileNameWithoutExtension(lower);
            if (stem.SequenceEqual(q) || lower.SequenceEqual(q)) return Matcher.Exact;
            if (lower.StartsWith(q)) return Matcher.Prefix - Math.Clamp(stem.Length - q.Length, 0, 50);
            // One letter is somewhere in most names: alone, it finds only those that start with it.
            if (q.Length == 1) return 0;
            var word = WordStartingWith(name, lower, q, from: 1);
            if (word > 0) return Matcher.WordPrefix - Math.Min(word * 10, 50);
            return Matcher.Substring - Math.Min(lower.IndexOf(q), 50);
        }

        // Several words: each starting a word of the name, in the order typed.
        var at = 0;
        foreach (var token in lowerTokens)
        {
            var found = NextWordStartingWith(name, lower, token, at);
            if (found < 0) return Matcher.Substring - 20;
            at = found + 1;
        }
        return Matcher.Words;
    }

    /// <summary>The best score a name can get when the longest typed word first appears <paramref name="position"/> characters in.</summary>
    public static double BestPossible(int tokenCount, int position) =>
        tokenCount > 1 ? Matcher.Words : position == 0 ? Matcher.Exact : Matcher.WordPrefix;

    /// <summary>Which word (0 = the first) starts with <paramref name="q"/>, counting from word <paramref name="from"/>; -1 if none.</summary>
    private static int WordStartingWith(ReadOnlySpan<char> name, ReadOnlySpan<char> lower, ReadOnlySpan<char> q, int from)
    {
        var word = -1;
        for (var i = 0; i < name.Length; i++)
        {
            if (!IsWordStart(name, i)) continue;
            word++;
            if (word >= from && lower[i..].StartsWith(q)) return word;
        }
        return -1;
    }

    /// <summary>Where the first word starting with <paramref name="q"/> at or after <paramref name="from"/> begins; -1 if none.</summary>
    private static int NextWordStartingWith(ReadOnlySpan<char> name, ReadOnlySpan<char> lower, ReadOnlySpan<char> q, int from)
    {
        // Only where q occurs at all: IndexOf skips ahead with vector instructions.
        while (from < lower.Length)
        {
            var found = lower[from..].IndexOf(q);
            if (found < 0) return -1;
            var at = from + found;
            if (IsWordStart(name, at)) return at;
            from = at + 1;
        }
        return -1;
    }

    /// <summary>As <see cref="Matcher.WordStarts"/>: after a space or symbol, or a capital after a small letter.</summary>
    private static bool IsWordStart(ReadOnlySpan<char> name, int i)
    {
        var c = name[i];
        if (!(char.IsAsciiLetterOrDigit(c) || (c > 127 && char.IsLetterOrDigit(c)))) return false;
        if (i == 0) return true;
        var before = name[i - 1];
        if (!(char.IsAsciiLetterOrDigit(before) || (before > 127 && char.IsLetterOrDigit(before)))) return true;
        return char.IsUpper(c) && char.IsLower(before);
    }
}
