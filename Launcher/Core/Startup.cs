namespace Launcher;

public static class Startup
{
    public const string BackgroundFlag = "--background";

    public static string Command(string exePath) => $"\"{exePath}\" {BackgroundFlag}";

    public static bool IsBackground(IEnumerable<string> args) =>
        args.Any(arg => string.Equals(arg, BackgroundFlag, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Which Start menu entries are worth listing: not uninstallers, read-mes or help files.</summary>
public static class AppFilter
{
    private static readonly string[] DocumentExtensions = [".chm", ".txt", ".pdf", ".htm", ".html", ".rtf", ".md", ".ini", ".log"];

    public static bool Keep(string name, string id)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id)) return false;
        if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)) return false;
        return !DocumentExtensions.Any(ext => id.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }
}
