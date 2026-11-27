using System.Text.Json;

namespace Launcher;

/// <summary>The last list of apps, kept on disk so the launcher has it the moment it starts.</summary>
public static class AppListFile
{
    public static List<AppEntry> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            return (JsonSerializer.Deserialize<List<AppEntry>>(File.ReadAllText(path)) ?? [])
                .Where(e => e.Kind == EntryKind.App && AppFilter.Keep(e.Name, e.Id))
                .ToList();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static void Save(string path, IReadOnlyList<AppEntry> apps)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(apps));
        File.Move(temporary, path, overwrite: true);
    }
}
