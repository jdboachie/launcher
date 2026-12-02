using System.Text.Json;

namespace Launcher;

public sealed class AppSettings
{
    /// <summary>The shortcut that opens the launcher: "Win" (the Windows key on its own, in place of Start), or one such as "Alt+Space".</summary>
    public string Hotkey { get; set; } = "Win";

    /// <summary>Whether Win+R opens the launcher's Run in place of Windows' Run box.</summary>
    public bool TakeOverWinR { get; set; } = true;

    public bool StartWithWindows { get; set; } = true;

    public FileSearchSettings FileSearch { get; set; } = new();

    /// <summary>Whether classic Outlook's mail is searched too, as Windows indexes it (see <see cref="OutlookMail"/>).</summary>
    public bool SearchMail { get; set; } = true;

    /// <summary>
    /// The search page offered when nothing matches: its address, with %s where the words go. Empty turns it off.
    /// </summary>
    public string WebSearch { get; set; } = "https://www.google.com/search?q=%s";
}

public sealed class FileSearchSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>The folders searched, with everything in them. Environment variables such as %USERPROFILE% work.</summary>
    public List<string> Folders { get; set; } = ["%USERPROFILE%"];

    /// <summary>
    /// Folders left out wherever they are, by name: app data, and what tools generate (packages, build output).
    /// Hidden folders and those starting with a dot (.git, .vscode) are always left out.
    /// </summary>
    public List<string> SkipFolders { get; set; } =
        ["AppData", "node_modules", "bin", "obj", "packages", "__pycache__", "venv", "target", "dist", "build"];
}

public static class SettingsFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>
    /// Reads the settings, writing the defaults out the first time so there's a file to edit, and adding settings
    /// that are new since it was written (with their defaults) so they can be found there too.
    /// </summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                var defaults = new AppSettings();
                Save(path, defaults);
                return defaults;
            }
            var text = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<AppSettings>(text, Options) ?? new();
            if (HasMissingSettings(text)) Save(path, settings);
            return settings;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    private static bool HasMissingSettings(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.ValueKind == JsonValueKind.Object &&
               typeof(AppSettings).GetProperties().Any(p => !document.RootElement.TryGetProperty(p.Name, out _));
    }

    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
