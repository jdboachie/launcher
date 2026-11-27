namespace Launcher;

/// <summary>
/// Works out which app in the list a window belongs to, the way the taskbar groups windows: by the window's
/// app id (AppUserModelID) when it has one, otherwise by its program, matched to the app whose shortcut starts it.
/// </summary>
public sealed class AppWindowMatcher
{
    private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _programs = new(StringComparer.OrdinalIgnoreCase);

    public AppWindowMatcher(IEnumerable<AppEntry> entries)
    {
        foreach (var app in entries.Where(e => e.Kind == EntryKind.App))
        {
            _ids.TryAdd(app.Id, app.Id);
            if (string.IsNullOrEmpty(app.Program)) continue;
            // A program several apps start (cmd.exe behind a dozen "command prompts") says nothing about which one is open.
            _programs[app.Program] = _programs.ContainsKey(app.Program) ? null : app.Id;
        }
    }

    /// <summary>The id of the app a window with this app id and program belongs to, or null if it's none of them.</summary>
    public string? Match(string? appId, string? program)
    {
        // A window with its own app id has its own taskbar button: it only belongs to the app with that id.
        if (!string.IsNullOrEmpty(appId)) return _ids.GetValueOrDefault(appId);
        return !string.IsNullOrEmpty(program) ? _programs.GetValueOrDefault(program) : null;
    }
}
