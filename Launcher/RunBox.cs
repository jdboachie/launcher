using System.Diagnostics;
using Microsoft.Win32;
using Windows.Win32;

namespace Launcher;

/// <summary>
/// Runs a command as Windows' Run box does (see <see cref="RunTargets"/>), and shares Run's list of the commands run
/// lately (see <see cref="RunHistory"/>), so Run in the launcher and Windows' list the same ones.
/// </summary>
internal static class RunBox
{
    private const string HistoryKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU";
    private const string AppPathsKey = @"Software\Microsoft\Windows\CurrentVersion\App Paths\";

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static readonly object HistoryGate = new();

    /// <summary>The folders on the PATH, as written there but for a trailing backslash.</summary>
    private static readonly List<string> PathFolders = Split(Environment.GetEnvironmentVariable("PATH"))
        .Select(f => Path.TrimEndingDirectorySeparator(Environment.ExpandEnvironmentVariables(f.Trim('"'))))
        .Where(f => f.Length > 0)
        .ToList();

    /// <summary>
    /// What's in each folder on the PATH, by name, read once a minute at most: a command is looked for in each, under
    /// each of the programs' extensions, as it's typed, and asking the disk each time would hold up typing.
    /// </summary>
    private static readonly Dictionary<string, (DateTime ReadAt, HashSet<string> Names)> Listed = new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan ListingMaxAge = TimeSpan.FromMinutes(1);

    /// <summary>What this PC's commands name: its PATH, its programs' extensions, App Paths and protocols, as Run finds them.</summary>
    public static RunTargets Targets { get; } = new(
        Exists,
        Home,
        PathFolders,
        Split(Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD"),
        AppPath,
        IsProtocol);

    /// <summary>
    /// Where Run's icon is, as its entry on the classic Start menu is registered ("Run…", by its CLSID); if that can't
    /// be read, where Windows keeps it.
    /// </summary>
    public static string IconLocation
    {
        get
        {
            try
            {
                using var key = Registry.ClassesRoot.OpenSubKey(@"CLSID\{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}\DefaultIcon");
                if (key?.GetValue(null) is string { Length: > 0 } location) return location;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
            }
            return @"%SystemRoot%\System32\imageres.dll,-100";
        }
    }

    /// <summary>What's typed, with its environment variables expanded ("%temp%"), as Run expands them.</summary>
    public static string Expand(string text) => Environment.ExpandEnvironmentVariables(text.Trim());

    /// <summary>
    /// Runs <paramref name="text"/>, starting in your home folder as Run does; as administrator with
    /// <paramref name="admin"/>. Once it's started, it's added to Run's list. Throws if it couldn't be run.
    /// </summary>
    public static void Run(string text, bool admin)
    {
        var command = Targets.Split(Expand(text));
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        var start = new ProcessStartInfo(command.Target, command.Arguments) { UseShellExecute = true, WorkingDirectory = Home };
        if (admin) start.Verb = "runas";
        Process.Start(start)?.Dispose();
        try
        {
            Remember(text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // It ran; only the list missed it.
            App.Log(e);
        }
    }

    /// <summary>Run's list of the commands run lately; none if it can't be read.</summary>
    public static RunHistory History()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(HistoryKey);
            if (key is null) return new RunHistory(null, new Dictionary<string, string>());
            var values = key.GetValueNames()
                .Where(n => n.Length == 1)
                .Select(n => (Name: n, Value: key.GetValue(n) as string))
                .Where(v => v.Value is not null)
                .ToDictionary(v => v.Name, v => v.Value!);
            return new RunHistory(key.GetValue("MRUList") as string, values);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new RunHistory(null, new Dictionary<string, string>());
        }
    }

    private static void Remember(string text)
    {
        lock (HistoryGate)
        {
            var change = History().Add(text);
            using var key = Registry.CurrentUser.CreateSubKey(HistoryKey);
            key.SetValue(change.Letter, change.Value);
            key.SetValue("MRUList", change.Order);
        }
    }

    /// <summary>Whether a file or folder is at <paramref name="path"/>: in a folder on the PATH, by its listing.</summary>
    private static bool Exists(string path)
    {
        if (Path.GetDirectoryName(path) is not { } folder || !PathFolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            return File.Exists(path) || Directory.Exists(path);
        lock (Listed)
        {
            if (!Listed.TryGetValue(folder, out var listing) || DateTime.UtcNow - listing.ReadAt > ListingMaxAge)
                Listed[folder] = listing = (DateTime.UtcNow, Names(folder));
            return listing.Names.Contains(Path.GetFileName(path));
        }
    }

    /// <summary>A folder's names; none for one on the network, which can take seconds to answer (running still finds what's there).</summary>
    private static HashSet<string> Names(string folder)
    {
        if (folder.StartsWith(@"\\", StringComparison.Ordinal)) return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            return new HashSet<string>(Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>The program App Paths registers under <paramref name="name"/> ("chrome.exe"), yours before the machine's.</summary>
    private static string? AppPath(string name)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(AppPathsKey + name);
                if (key?.GetValue(null) is string path && path.Trim().Trim('"') is { Length: > 0 } program)
                    return Environment.ExpandEnvironmentVariables(program);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
            }
        }
        return null;
    }

    /// <summary>Whether <paramref name="scheme"/> is a registered protocol ("ms-settings", "mailto"), as Windows opens addresses by.</summary>
    private static bool IsProtocol(string scheme)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(scheme);
            return key?.GetValue("URL Protocol") is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return false;
        }
    }

    private static List<string> Split(string? list) =>
        (list ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
