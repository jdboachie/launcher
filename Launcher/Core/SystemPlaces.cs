namespace Launcher;

/// <summary>
/// A place File Explorer has that isn't a file or folder on disk, such as This PC or the Recycle Bin: opened by its
/// shell name (<paramref name="Target"/>), shown by <paramref name="Name"/>, and found by that or by other words people
/// use for it (<paramref name="Words"/>: "trash").
/// </summary>
public sealed record SystemPlace(string Target, string Name, string[] Words);

/// <summary>
/// File Explorer's own places, found by name as Windows Search finds This PC and the Recycle Bin. Neither the apps
/// (they're not in Start) nor the file index (they're not on disk) has them.
/// </summary>
public static class SystemPlaces
{
    /// <summary>
    /// The places, in English; their names are the shell's, in the user's language, once read (see <see cref="Named"/>).
    /// Those in File Explorer's navigation pane, and two folders of Windows' own people go to by name.
    /// </summary>
    public static IReadOnlyList<SystemPlace> Known { get; } =
    [
        new("shell:MyComputerFolder", "This PC", ["My Computer", "Computer", "Drives"]),
        new(RecycleBin.Target, "Recycle Bin", ["Trash", "Deleted files"]),
        new("shell:NetworkPlacesFolder", "Network", ["Network places"]),
        // File Explorer's Home, which was Quick access.
        new("shell:::{f874310e-b6b7-47dc-bc84-b9e6b38f5903}", "Home", ["Quick access"]),
        new("shell:::{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}", "Gallery", []),
        new("shell:Libraries", "Libraries", []),
        new("shell:Fonts", "Fonts", []),
    ];

    /// <summary>A place ranks just below an app that matches as well, as a command does.</summary>
    public const double Penalty = 5;

    /// <summary>One found by another word ranks a tier below one found by name, as a Settings page does.</summary>
    public const double WordPenalty = 100;

    /// <summary>
    /// The places with their names as the shell gives them in the user's language (<paramref name="nameOf"/>, by
    /// target; null or empty keeps the English). A place renamed is still found by its English name.
    /// </summary>
    public static List<SystemPlace> Named(IEnumerable<SystemPlace> places, Func<string, string?> nameOf) =>
        places.Select(p => nameOf(p.Target) is { Length: > 0 } name && name != p.Name
            ? p with { Name = name, Words = [p.Name, .. p.Words] }
            : p).ToList();

    /// <summary>
    /// The places <paramref name="query"/> finds, best first, scored on the apps' scale (see <see cref="Matcher"/>),
    /// with <paramref name="bonus"/> (for use, by target) in their scores. None for nothing typed.
    /// </summary>
    public static List<(SystemPlace Place, double Score)> Search(IEnumerable<SystemPlace> places, string query,
        Func<string, double>? bonus = null)
    {
        if (query.Trim().Length == 0) return [];
        var hits = new List<(SystemPlace Place, double Score)>();
        foreach (var place in places)
        {
            double score = Matcher.Score(query, place.Name);
            foreach (var word in place.Words)
                if (Matcher.Score(query, word) is > 0 and var byWord) score = Math.Max(score, byWord - WordPenalty);
            if (score <= 0) continue;
            hits.Add((place, score + (bonus?.Invoke(place.Target) ?? 0) - Penalty));
        }
        return hits.OrderByDescending(h => h.Score).ToList();
    }
}
