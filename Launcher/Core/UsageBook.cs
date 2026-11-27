using System.Text.Json;

namespace Launcher;

public sealed record Usage(int Count, DateTime Last);

/// <summary>How often and how recently each entry was opened, so what you use rises to the top.</summary>
public sealed class UsageBook
{
    public const double MaxBonus = 200;
    private const int MaxCount = 20;

    private readonly Dictionary<string, Usage> _entries;

    public UsageBook(Dictionary<string, Usage>? entries = null) =>
        _entries = entries is null ? new(StringComparer.OrdinalIgnoreCase) : new(entries, StringComparer.OrdinalIgnoreCase);

    public void Record(string id, DateTime now)
    {
        lock (_entries)
            _entries[id] = new Usage((_entries.TryGetValue(id, out var u) ? u.Count : 0) + 1, now);
    }

    /// <summary>Up to <see cref="MaxBonus"/>: opens (capped at 20), weighted by how recent the last one was.</summary>
    public double Bonus(string id, DateTime now)
    {
        Usage? usage;
        lock (_entries)
            if (!_entries.TryGetValue(id, out usage)) return 0;
        var age = now - usage.Last;
        var recency = age < TimeSpan.FromDays(1) ? 1.0
            : age < TimeSpan.FromDays(7) ? 0.7
            : age < TimeSpan.FromDays(30) ? 0.4
            : 0.2;
        return Math.Min(usage.Count, MaxCount) * (MaxBonus / MaxCount) * recency;
    }

    public static UsageBook Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            return new(JsonSerializer.Deserialize<Dictionary<string, Usage>>(File.ReadAllText(path)));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        string json;
        lock (_entries) json = JsonSerializer.Serialize(_entries);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
    }
}
