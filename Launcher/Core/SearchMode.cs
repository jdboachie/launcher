namespace Launcher;

/// <summary>What the launcher searches: everything, or one kind of thing (a mode, as Spotlight scopes a search).</summary>
public enum SearchMode
{
    All,
    Apps,
    Files,
    Mail,
    Settings,

    /// <summary>Not a search: what's typed is run, as Windows' Run box runs it (see <see cref="RunTargets"/>).</summary>
    Run,
}

/// <summary>
/// Entering a mode by typing its name and a colon ("mail:"), as a search engine takes "site:": what's typed after
/// the colon is the search. Each mode answers to its name, singular or plural, and to the word people use for it.
/// "from:" and "to:" go to mail and start a filter by person, as Mail on the Mac takes them: what follows is the
/// person's name, to pick them from the people found.
/// </summary>
public static class SearchModes
{
    private static readonly Dictionary<string, (SearchMode Mode, MailRole? Role)> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["apps"] = (SearchMode.Apps, null), ["app"] = (SearchMode.Apps, null),
        ["files"] = (SearchMode.Files, null), ["file"] = (SearchMode.Files, null),
        ["mail"] = (SearchMode.Mail, null), ["email"] = (SearchMode.Mail, null), ["emails"] = (SearchMode.Mail, null),
        ["from"] = (SearchMode.Mail, MailRole.From), ["to"] = (SearchMode.Mail, MailRole.To),
        ["settings"] = (SearchMode.Settings, null), ["setting"] = (SearchMode.Settings, null),
        ["run"] = (SearchMode.Run, null),
    };

    /// <summary>
    /// The mode <paramref name="text"/> starts by naming ("mail:bonus" is mail, searching "bonus"; "from:abe" is mail,
    /// picking who it's from among the people named "abe…"), and what's typed after the colon, spaces before it
    /// dropped. Null if it doesn't start with a mode's name and a colon.
    /// </summary>
    public static (SearchMode Mode, MailRole? Role, string Text)? Parse(string text)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0 || !Names.TryGetValue(text[..colon], out var named)) return null;
        return (named.Mode, named.Role, text[(colon + 1)..].TrimStart());
    }

    /// <summary>The mode's name, as its badge says it.</summary>
    public static string Name(SearchMode mode) => mode switch
    {
        SearchMode.Apps => "Apps",
        SearchMode.Files => "Files",
        SearchMode.Mail => "Mail",
        SearchMode.Settings => "Settings",
        SearchMode.Run => "Run",
        _ => "",
    };

    /// <summary>A filter's name, as its token says it.</summary>
    public static string Name(MailRole role) => role == MailRole.From ? "From" : "To";

    /// <summary>What's typed to enter a mode, or start a filter: "mail:", "from:".</summary>
    public static string Shortcut(SearchMode mode, MailRole? role) =>
        (role is { } r ? Name(r) : Name(mode)).ToLowerInvariant() + ":";

    /// <summary>
    /// The modes and filters offered as commands ("Search mail"), so they can be found by typing what they search
    /// rather than only by knowing their shortcut, which each one shows on its right to teach it.
    /// </summary>
    public static IReadOnlyList<(SearchMode Mode, MailRole? Role, string Name)> Offered { get; } =
    [
        (SearchMode.Apps, null, "Search apps"),
        (SearchMode.Files, null, "Search files"),
        (SearchMode.Mail, null, "Search mail"),
        (SearchMode.Mail, MailRole.From, "Search mail from someone"),
        (SearchMode.Mail, MailRole.To, "Search mail to someone"),
        (SearchMode.Settings, null, "Search settings"),
        (SearchMode.Run, null, "Run a command"),
    ];

    /// <summary>The fewest letters that suggest a mode: one starts too many words ("m" isn't asking for mail).</summary>
    private const int SuggestMinLength = 2;

    /// <summary>
    /// The modes and filters (of <see cref="Offered"/>) whose name, or a word people use for it, <paramref name="query"/>
    /// starts: "ma" suggests Search mail, "fr" Search mail from someone. Only for a single word of two letters or more,
    /// without the colon that enters a mode outright.
    /// </summary>
    public static IEnumerable<(SearchMode Mode, MailRole? Role, string Name)> Suggest(string query)
    {
        var typed = query.Trim();
        if (typed.Length < SuggestMinLength || typed.Any(c => c == ':' || char.IsWhiteSpace(c))) return [];
        var named = Names.Where(n => n.Key.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).Select(n => n.Value).ToHashSet();
        return Offered.Where(o => named.Contains((o.Mode, o.Role)));
    }

    /// <summary>
    /// The offers (of <see cref="Offered"/>) whose name <paramref name="query"/> starts, as a command is found by its
    /// name: "search mail" finds Search mail and its filters. Only once the name's first word is typed in full ("search"),
    /// since its start ("se") starts too much else.
    /// </summary>
    public static IEnumerable<(SearchMode Mode, MailRole? Role, string Name)> Named(string query)
    {
        var typed = string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return Offered.Where(o => typed.Length >= o.Name.IndexOf(' ') && o.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase));
    }
}
