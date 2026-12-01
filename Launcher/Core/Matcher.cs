namespace Launcher;

/// <summary>
/// How well a typed query matches a name. 0 means no match; higher is better.
/// Tiers, best first: exact, prefix, a word's prefix, every typed word a word's prefix,
/// initials ("vsc" → Visual Studio Code, "ps" → PowerShell), substring; then, below all of those, guesses at what
/// was meant, on one scale by how far the name is from what was typed: letters in order ("ntpd" → Notepad) and a typo
/// or two ("outlpok" → Outlook).
/// </summary>
public static class Matcher
{
    public const int Exact = 1000;
    public const int Prefix = 900;
    public const int WordPrefix = 800;
    public const int Words = 750;
    public const int Initials = 700;
    public const int Substring = 600;
    /// <summary>The best a guess at what was meant can score: letters in order, every one next to the last.</summary>
    public const int Guess = Substring - 100;
    public const int Fuzzy = 300;

    /// <summary>
    /// Whether a score is for what was typed found as typed (exact to inside the name), not a guess at what was meant
    /// (letters in order, a typo).
    /// </summary>
    public static bool IsAsTyped(int score) => score > Guess;

    /// <summary>
    /// How well <paramref name="query"/> matches <paramref name="name"/>. With <paramref name="forgiveTypos"/> false,
    /// a name typed with a typo isn't a match.
    /// </summary>
    public static int Score(string query, string name, bool forgiveTypos = true)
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

        var guess = compact.Length >= 2 ? InOrder(compact, n, starts) : 0;
        return forgiveTypos ? Math.Max(guess, Typos(q, n, starts)) : guess;
    }

    /// <summary>
    /// A name typed with a letter wrong, an extra one, or two swapped ("outlpok", "outllook", "otulook" → Outlook),
    /// from the start of the name or of a word in it. One typo from four letters typed, two from eight; the first
    /// letter has to be right, or a few letters would find half the names. One typo scores as letters in order that
    /// cost 200 (see <see cref="InOrder"/>): below letters dropped from a word, above letters scattered across words.
    /// A second costs 100 more, and each word in 20.
    /// </summary>
    private static int Typos(string q, string n, List<int> starts)
    {
        var letters = q.Count(c => c != ' ');
        var allowed = letters >= 8 ? 2 : letters >= 4 ? 1 : 0;
        if (allowed == 0) return 0;
        for (var word = 0; word < starts.Count; word++)
        {
            var from = starts[word];
            if (n[from] != q[0]) continue;
            var typos = TyposFromStart(q, n.AsSpan(from), allowed);
            if (typos <= allowed) return Guess - 100 * (typos + 1) - Math.Min(word * 20, 60);
        }
        return 0;
    }

    /// <summary>
    /// How few typos (letters changed, added, dropped or swapped) turn <paramref name="q"/> into the start of
    /// <paramref name="name"/>; more than <paramref name="most"/> if it takes more.
    /// </summary>
    private static int TyposFromStart(string q, ReadOnlySpan<char> name, int most)
    {
        // The start of the name can be at most this long to be within reach.
        var length = Math.Min(name.Length, q.Length + most);
        // d[i, j]: typos between q's first i letters and the name's first j (optimal string alignment).
        var d = new int[q.Length + 1, length + 1];
        for (var i = 0; i <= q.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= length; j++) d[0, j] = j;
        for (var i = 1; i <= q.Length; i++)
        for (var j = 1; j <= length; j++)
        {
            var cost = q[i - 1] == name[j - 1] ? 0 : 1;
            d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            if (i > 1 && j > 1 && q[i - 1] == name[j - 2] && q[i - 2] == name[j - 1])
                d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
        }
        // What's typed may stop anywhere in the name: the best of every start of it.
        var best = int.MaxValue;
        for (var j = 0; j <= length; j++) best = Math.Min(best, d[q.Length, j]);
        return best;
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

    /// <summary>
    /// Letters typed in order in the name, with others between ("ntpd" → Notepad, "pwsh" → PowerShell), scored by how
    /// far apart they land: nothing for a letter next to the last, 10 for each letter skipped in the same word, 20 to
    /// go on at the start of a later word, and 120 to land in the middle of one, as "teasm" does in "inTEl grAphicS
    /// comMand". The first letter costs nothing at the name's start, 20 at a later word's, 60 inside the first word and
    /// 120 inside a later one. Of every way the letters fit, the cheapest counts; 0 if they don't fit.
    /// </summary>
    private static int InOrder(string q, string n, List<int> starts)
    {
        // Most names don't have the letters in order at all: a single pass rules them out before the search for the best fit.
        var found = 0;
        for (var i = 0; i < n.Length && found < q.Length; i++)
            if (n[i] == q[found]) found++;
        if (found < q.Length) return 0;

        // Which word each letter is in (-1 before the first).
        var wordOf = new int[n.Length];
        for (int i = 0, word = -1; i < n.Length; i++)
        {
            if (word + 1 < starts.Count && starts[word + 1] == i) word++;
            wordOf[i] = word;
        }
        bool IsStart(int i) => wordOf[i] >= 0 && starts[wordOf[i]] == i;

        // cost[j]: the cheapest way to fit the letters so far with the last of them at j (int.MaxValue: no way).
        var cost = new int[n.Length];
        for (var j = 0; j < n.Length; j++)
            cost[j] = n[j] != q[0] ? int.MaxValue : j == 0 ? 0 : IsStart(j) ? 20 : wordOf[j] <= 0 ? 60 : 120;
        for (var qi = 1; qi < q.Length; qi++)
        {
            var next = new int[n.Length];
            Array.Fill(next, int.MaxValue);
            for (var j = qi; j < n.Length; j++)
            {
                if (n[j] != q[qi]) continue;
                for (var k = qi - 1; k < j; k++)
                {
                    if (cost[k] == int.MaxValue) continue;
                    var step = j == k + 1 ? 0 : wordOf[j] == wordOf[k] ? 10 * (j - k - 1) : IsStart(j) ? 20 : 120;
                    next[j] = Math.Min(next[j], cost[k] + step);
                }
            }
            cost = next;
        }
        var best = cost.Min();
        return best == int.MaxValue ? 0 : Math.Clamp(Guess - best, 10, Guess);
    }
}
