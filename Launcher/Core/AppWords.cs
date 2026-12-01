namespace Launcher;

/// <summary>
/// A kind of app Windows knows a program as, from its Default apps' registrations
/// (<c>Software\Clients\{Kind}\{app}\shell\open\command</c>): "StartMenuInternet" for a browser, "Mail", "Media"….
/// </summary>
public sealed record AppKind(string Kind, string Program);

/// <summary>
/// Other words apps and commands are found by, as Settings' pages are by Windows' keywords: "browser" finds every
/// browser, "screenshot" Snipping Tool, "power off" Shut down. Apps of a kind Windows knows (a browser, a mail app, a
/// media player…) get that kind's words, whichever apps they are; Windows' own apps, which don't register a kind, and
/// the launcher's commands have words of their own here.
/// </summary>
public static class AppWords
{
    /// <summary>Words for each kind of app Windows knows, by the name of its key under <c>Software\Clients</c>.</summary>
    private static readonly Dictionary<string, string[]> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["StartMenuInternet"] = ["browser", "web browser", "internet"],
        ["Mail"] = ["email", "e-mail"],
        ["Media"] = ["media player", "music player", "video player"],
        ["Spreadsheet"] = ["spreadsheet"],
        ["Word Processing"] = ["word processor"],
        ["Presentation"] = ["presentation", "slides"],
        ["Note Taking"] = ["notes", "note taking"],
        ["Contacts"] = ["contacts", "address book"],
        ["Calendar"] = ["calendar", "agenda"],
    };

    /// <summary>
    /// Words for Windows' own apps and the launcher's commands, by a Store app's package ("Microsoft.ScreenSketch"),
    /// a desktop app's program ("taskmgr.exe"), or the ID Start knows it by ("Microsoft.Windows.Explorer", "power:lock").
    /// </summary>
    private static readonly Dictionary<string, string[]> Own = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.ScreenSketch"] = ["screenshot", "screen capture", "screen recording"],
        ["SnippingTool.exe"] = ["screenshot", "screen capture"],
        ["Microsoft.WindowsTerminal"] = ["command line", "console", "shell"],
        ["cmd.exe"] = ["command line", "console", "shell"],
        ["powershell.exe"] = ["command line", "console", "shell"],
        ["pwsh.exe"] = ["command line", "console", "shell"],
        ["taskmgr.exe"] = ["processes", "end task"],
        ["Microsoft.Windows.Explorer"] = ["file manager", "folders"],
        ["regedit.exe"] = ["registry"],
        ["Microsoft.WindowsNotepad"] = ["text editor"],
        ["notepad.exe"] = ["text editor"],
        ["Microsoft.Paint"] = ["drawing", "image editor"],
        ["mspaint.exe"] = ["drawing", "image editor"],
        ["Microsoft.Windows.Photos"] = ["photo viewer", "pictures", "images"],
        ["Microsoft.WindowsCamera"] = ["webcam"],
        ["Microsoft.ZuneMusic"] = ["music player", "video player", "music"],
        ["Microsoft.WindowsAlarms"] = ["alarm", "timer", "stopwatch"],
        ["Microsoft.WindowsSoundRecorder"] = ["voice recorder", "audio recorder"],
        ["Microsoft.WindowsStore"] = ["app store"],
        ["Microsoft.OutlookForWindows"] = ["email", "e-mail"],
        ["Microsoft.SecHealthUI"] = ["antivirus", "virus", "firewall"],
        ["Microsoft.Todos"] = ["tasks", "to do list", "reminders"],
        ["charmap.exe"] = ["symbols", "special characters"],
        ["cleanmgr.exe"] = ["free up space", "temporary files"],
        ["power:lock"] = ["lock screen", "lock computer", "lock pc"],
        ["power:sleep"] = ["suspend", "standby"],
        ["power:shutdown"] = ["shutdown", "power off", "turn off", "switch off"],
        ["launcher:quit"] = ["exit", "close launcher"],
        ["launcher:settings"] = ["preferences", "options"],
        ["launcher:startup"] = ["startup", "autostart", "run at sign in"],
    };

    /// <summary>
    /// The words each of <paramref name="entries"/> is found by, by its ID; those with none are left out. An app is of
    /// a kind in <paramref name="kinds"/> when it runs that kind's program: the same path, or failing that (a path
    /// written another way), the same program's name.
    /// </summary>
    public static Dictionary<string, string[]> For(IEnumerable<AppEntry> entries, IReadOnlyList<AppKind> kinds)
    {
        var byPath = kinds.ToLookup(k => k.Program, StringComparer.OrdinalIgnoreCase);
        var byName = kinds.ToLookup(k => Path.GetFileName(k.Program), StringComparer.OrdinalIgnoreCase);
        var found = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var program = entry.Program ?? ProgramInId(entry.Id);
            var ofKind = program is null ? []
                : byPath[program].Any() ? byPath[program]
                : byName[Path.GetFileName(program)];
            var words = ofKind.SelectMany(k => Kinds.GetValueOrDefault(k.Kind) ?? [])
                .Concat(Keys(entry, program).SelectMany(key => Own.GetValueOrDefault(key) ?? []))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (words.Length > 0) found[entry.Id] = words;
        }
        return found;
    }

    /// <summary>
    /// The program a command runs ("C:\…\chrome.exe" from <c>"C:\…\chrome.exe" -- "%1"</c>): quoted, or up to the
    /// first ".exe" (its path may have spaces unquoted). Null if it runs no .exe.
    /// </summary>
    public static string? ProgramOf(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            var quoted = end > 0 ? command[1..end] : command[1..];
            return quoted.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? quoted : null;
        }
        var exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 && (exe + 4 == command.Length || char.IsWhiteSpace(command[exe + 4])) ? command[..(exe + 4)] : null;
    }

    /// <summary>
    /// What an app is known by in <see cref="Own"/>: its ID, a Store app's package (the ID up to "_"), and its
    /// program's name.
    /// </summary>
    private static IEnumerable<string> Keys(AppEntry entry, string? program)
    {
        yield return entry.Id;
        if (entry.Id.Contains('!') && entry.Id.IndexOf('_') is > 0 and var package) yield return entry.Id[..package];
        if (program is not null) yield return Path.GetFileName(program);
    }

    /// <summary>
    /// The program an app's ID names, where Start gives it no shortcut to read: a path ("{…}\cmd.exe"), or Office's
    /// "Microsoft.Office.OUTLOOK.EXE.15".
    /// </summary>
    private static string? ProgramInId(string id)
    {
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return id;
        const string office = "Microsoft.Office.";
        if (id.StartsWith(office, StringComparison.OrdinalIgnoreCase)
            && id.IndexOf(".exe", office.Length, StringComparison.OrdinalIgnoreCase) is > 0 and var exe)
            return id[office.Length..(exe + 4)];
        return null;
    }
}
