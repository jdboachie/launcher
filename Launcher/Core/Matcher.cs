namespace Launcher;

/// <summary>
/// How well a typed query matches a name. 0 means no match; higher is better.
/// Tiers, best first: exact, prefix, a word's prefix, every typed word a word's prefix,
/// initials ("vsc" → Visual Studio Code, "ps" → PowerShell), substring, letters in order.
/// </summary>
public static class Matcher
{
    public const int Exact = 1000;
    public const int Prefix = 900;
    public const int WordPrefix = 800;
    public const int Words = 750;
    public const int Initials = 700;
    public const int Substring = 600;
    public const int Fuzzy = 300;

    public static int Score(string query, string name)
    {
        var q = query.Trim().ToLowerInvariant();
        if (q.Length == 0) return 1;
        var n = name.ToLowerInvariant();

        if (n == q) return Exact;
        if (n.StartsWith(q, StringComparison.Ordinal)) return Prefix - Math.Min(n.Length - q.Length, 50);

        var starts = WordStarts(name);
        for (var i = 1; i < starts.Count; i++)
            if (n.AsSpan(starts[i]).StartsWith(q, StringComparison.Ordinal)) return WordPrefix - Math.Min(i * 10, 50);

        var tokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length > 1 && TokensInOrder(tokens, n, starts)) return Words;

        var compact = q.Replace(" ", "");
        if (compact.Length >= 2)
        {
            var initials = string.Concat(starts.Select(s => n[s]));
            if (initials.StartsWith(compact, StringComparison.Ordinal)) return Initials - Math.Min(initials.Length - compact.Length, 20);
        }

        var at = n.IndexOf(q, StringComparison.Ordinal);
        if (at >= 0) return Substring - Math.Min(at, 50);

        return compact.Length >= 2 ? InOrder(compact, n, starts) : 0;
    }

    /// <summary>Where each word starts: after a space or symbol, or a capital after a small letter (PowerShell).</summary>
    public static List<int> WordStarts(string name)
    {
        var starts = new List<int>();
        for (var i = 0; i < name.Length; i++)
        {
            if (!char.IsLetterOrDigit(name[i])) continue;
            if (i == 0 || !char.IsLetterOrDigit(name[i - 1]) || (char.IsUpper(name[i]) && char.IsLower(name[i - 1])))
                starts.Add(i);
        }
        return starts;
    }

    private static bool TokensInOrder(string[] tokens, string n, List<int> starts)
    {
        var word = 0;
        foreach (var token in tokens)
        {
            while (word < starts.Count && !n.AsSpan(starts[word]).StartsWith(token, StringComparison.Ordinal)) word++;
            if (word == starts.Count) return false;
            word++;
        }
        return true;
    }

    private static int InOrder(string q, string n, List<int> starts)
    {
        int qi = 0, last = -2, bonus = 0, gaps = 0;
        for (var i = 0; i < n.Length && qi < q.Length; i++)
        {
            if (n[i] != q[qi]) continue;
            if (starts.Contains(i)) bonus += 10;
            if (i == last + 1) bonus += 5;
            else if (last >= 0) gaps += i - last - 1;
            last = i;
            qi++;
        }
        if (qi < q.Length) return 0;
        return Math.Clamp(Fuzzy + bonus - gaps, 100, Substring - 100);
    }
}
