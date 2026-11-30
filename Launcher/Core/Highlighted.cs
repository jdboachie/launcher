namespace Launcher;

/// <summary>
/// Text with the parts that match what was typed marked, so a row can highlight them: each word typed, where it
/// starts a word of the text ("bon" in "Q4 Bonus" marks "Bon"). <paramref name="Lead"/>, if any, goes before it, set
/// apart as a whole (an email's sender, before its subject), with its own matches (<paramref name="LeadMatches"/>).
/// </summary>
public sealed record Highlighted(
    string Text,
    IReadOnlyList<(int Start, int Length)> Matches,
    string Lead = "",
    IReadOnlyList<(int Start, int Length)>? LeadMatches = null)
{
    /// <summary>
    /// <paramref name="text"/> (and <paramref name="lead"/>) with every word of <paramref name="query"/> marked where
    /// it starts a word, words split as the search splits them (letters and digits; see
    /// <see cref="OutlookMail.Words"/>). Of two typed words that both start a word, the longer is marked.
    /// </summary>
    public static Highlighted Of(string text, string query, string lead = "")
    {
        var typed = OutlookMail.Words(query);
        return new Highlighted(text, Find(text, typed), lead, Find(lead, typed));
    }

    private static List<(int, int)> Find(string text, List<string> typed)
    {
        var matches = new List<(int, int)>();
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var inWord = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (inWord && start < 0) start = i;
            if (inWord || start < 0) continue;
            var word = text[start..i];
            var longest = typed.Where(t => word.StartsWith(t, StringComparison.CurrentCultureIgnoreCase)).MaxBy(t => t.Length);
            if (longest is not null) matches.Add((start, longest.Length));
            start = -1;
        }
        return matches;
    }

    /// <summary>The text in pieces, in order, each marked or not; empty pieces left out.</summary>
    public IEnumerable<(string Text, bool Match)> Pieces()
    {
        var at = 0;
        foreach (var (start, length) in Matches)
        {
            if (start > at) yield return (Text[at..start], false);
            yield return (Text.Substring(start, length), true);
            at = start + length;
        }
        if (at < Text.Length) yield return (Text[at..], false);
    }
}
