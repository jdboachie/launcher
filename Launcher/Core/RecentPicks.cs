using System.Text.Json;
using System.Text.Json.Serialization;

namespace Launcher;

/// <summary>Something picked after a search: what's needed to show its row again, and when.</summary>
public sealed record RecentPick(string Id, string Name, EntryKind Kind, DateTime At);

/// <summary>
/// What you searched for lately and picked, to lead the list when nothing's typed, as Windows Search's home leads
/// with recent searches. Only a pick made after typing counts (one from the empty list isn't a search), and only of
/// what can be opened again: an app, file, folder, Settings page or place, not a command or an email. Each is kept
/// once, at its latest pick; the newest <see cref="Kept"/> are kept.
/// </summary>
public sealed class RecentPicks
{
    public const int Kept = 20;

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly List<RecentPick> _picks;

    public RecentPicks(IEnumerable<RecentPick>? picks = null) => _picks = picks?.ToList() ?? [];

    /// <summary>Notes <paramref name="entry"/> picked, if <paramref name="query"/> was typed to find it and it's something to open again.</summary>
    public void Record(string query, AppEntry entry, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(query) || !Opens(entry.Kind)) return;
        lock (_picks)
        {
            _picks.RemoveAll(p => p.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
            _picks.Insert(0, new RecentPick(entry.Id, entry.Name, entry.Kind, now));
            if (_picks.Count > Kept) _picks.RemoveRange(Kept, _picks.Count - Kept);
        }
    }

    /// <summary>The newest <paramref name="count"/> picks, leaving out those no longer there (<paramref name="stillThere"/>).</summary>
    public List<RecentPick> Latest(int count, Func<RecentPick, bool> stillThere)
    {
        List<RecentPick> picks;
        lock (_picks) picks = [.. _picks];
        return picks.OrderByDescending(p => p.At).Where(stillThere).Take(count).ToList();
    }

    /// <summary>
    /// The IDs of what the empty list shows: the recent picks (<paramref name="recent"/>), then the rest, leaving out
    /// any already among the picks, so an app picked lately isn't listed twice.
    /// </summary>
    public static List<string> Lead<T>(IReadOnlyList<string> recent, IEnumerable<T> rest, Func<T, string> idOf)
    {
        var shown = new HashSet<string>(recent, StringComparer.OrdinalIgnoreCase);
        return [.. recent, .. rest.Select(idOf).Where(shown.Add)];
    }

    public static RecentPicks Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            return new(JsonSerializer.Deserialize<List<RecentPick>>(File.ReadAllText(path), Json));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        string json;
        lock (_picks) json = JsonSerializer.Serialize(_picks, Json);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
    }

    private static bool Opens(EntryKind kind) =>
        kind is EntryKind.App or EntryKind.File or EntryKind.Folder or EntryKind.Setting or EntryKind.Place;
}
