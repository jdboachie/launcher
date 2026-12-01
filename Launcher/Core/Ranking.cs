namespace Launcher;

public enum EntryKind
{
    App,
    Command,
    File,
    Folder,
    Setting,
    Mail,
    Person,
    Place,
}

/// <summary>
/// Something the launcher can open: an app (its id is its Start menu parsing name) or a built-in command.
/// <paramref name="Program"/> is the .exe a desktop app's shortcut starts, if any.
/// </summary>
public sealed record AppEntry(string Id, string Name, EntryKind Kind = EntryKind.App, string? Program = null);

public static class Ranking
{
    /// <summary>
    /// Empty query: apps you use, most first, then every other app A–Z (commands only show when searched).
    /// Otherwise: matches, by how well they match plus how much you use them.
    /// </summary>
    public static List<AppEntry> Rank(string query, IReadOnlyList<AppEntry> entries, UsageBook usage, DateTime now,
        IReadOnlyDictionary<string, string[]>? words = null)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return entries
                .Where(e => e.Kind == EntryKind.App)
                .OrderByDescending(e => usage.Bonus(e.Id, now))
                .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        return Score(query, entries, usage, now, words).Select(m => m.Entry).ToList();
    }

    /// <summary>
    /// A match on one of an entry's other words (see <see cref="AppWords"/>) scores this much less than the same match
    /// on its name: an app called "Browser" comes before the browsers found by the word.
    /// </summary>
    public const int WordPenalty = 100;

    /// <summary>
    /// The matches for a typed query, best first, with the scores they were ranked by (to rank files among them).
    /// Names found with a typo are left out when any is found as typed: "paint" finds Paint, not PowerPoint too.
    /// An entry is also found by its <paramref name="words"/> (by ID), as typed only, from the start of a word in them.
    /// </summary>
    public static List<(AppEntry Entry, double Score)> Score(string query, IReadOnlyList<AppEntry> entries, UsageBook usage, DateTime now,
        IReadOnlyDictionary<string, string[]>? words = null)
    {
        var matches = entries.Select(e => (Entry: e, Score: Math.Max(Matcher.Score(query, e.Name, forgiveTypos: false), ByWords(query, e, words))))
            .ToList();
        if (!matches.Any(m => Matcher.IsAsTyped(m.Score)))
            matches = matches.Select(m => m.Score > 0 ? m : (m.Entry, Matcher.Score(query, m.Entry.Name))).ToList();
        return matches
            .Where(m => m.Score > 0)
            .Select(m => (m.Entry, Score: m.Score + usage.Bonus(m.Entry.Id, now) - (m.Entry.Kind == EntryKind.Command ? 5 : 0)))
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Entry.Name.Length)
            .ThenBy(m => m.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>The best score on an entry's other words, if what's typed starts a word in one; else 0.</summary>
    private static int ByWords(string query, AppEntry entry, IReadOnlyDictionary<string, string[]>? words)
    {
        if (words is null || !words.TryGetValue(entry.Id, out var mine)) return 0;
        var best = 0;
        foreach (var word in mine)
            if (Matcher.Score(query, word, forgiveTypos: false) is var score && score >= Matcher.Words)
                best = Math.Max(best, score - WordPenalty);
        return best;
    }
}
