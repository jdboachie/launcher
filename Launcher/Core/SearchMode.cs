namespace Launcher;

/// <summary>What the launcher searches: everything, or one kind of thing (a mode, as Spotlight scopes a search).</summary>
public enum SearchMode
{
    All,
    Apps,
    Files,
    Mail,
    Settings,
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
        _ => "",
    };

    /// <summary>A filter's name, as its token says it.</summary>
    public static string Name(MailRole role) => role == MailRole.From ? "From" : "To";
}
