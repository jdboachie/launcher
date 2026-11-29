using System.Text.Json;

namespace Launcher;

public sealed class AppSettings
{
    /// <summary>The shortcut that opens the launcher: "Win" (the Windows key on its own, in place of Start), or one such as "Alt+Space".</summary>
    public string Hotkey { get; set; } = "Win";

    public bool StartWithWindows { get; set; } = true;
}

public static class SettingsFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Reads the settings, writing the defaults out the first time so there's a file to edit.</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new();
            var defaults = new AppSettings();
            Save(path, defaults);
            return defaults;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
