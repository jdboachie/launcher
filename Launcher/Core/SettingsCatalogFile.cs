using System.Text.Json;

namespace Launcher;

/// <summary>
/// Windows' Settings search data, read and named in the user's language, kept on disk: naming a thousand settings
/// takes Windows several seconds. It's read afresh when the data changes (a Windows update), the language does, or
/// the launcher reads it differently (<see cref="Format"/>).
/// </summary>
public static class SettingsCatalogFile
{
    /// <summary>How <see cref="SettingsCatalog.ParseSearchData"/> reads the data; a change to it means reading it again.</summary>
    public const int Format = 2;

    private sealed record Saved(int Format, string Source, long Stamp, string Language, List<WindowsSetting> Settings);

    /// <summary>The saved settings, if they were read from <paramref name="source"/> as it is now, in <paramref name="language"/>.</summary>
    public static List<WindowsSetting>? Load(string path, string source, long stamp, string language)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
            return saved is not null && saved.Format == Format && saved.Stamp == stamp && saved.Language == language
                && string.Equals(saved.Source, source, StringComparison.OrdinalIgnoreCase)
                ? saved.Settings
                : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public static void Save(string path, string source, long stamp, string language, List<WindowsSetting> settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Saved(Format, source, stamp, language, settings)));
        File.Move(temporary, path, overwrite: true);
    }
}
