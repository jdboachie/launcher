namespace Launcher;

/// <summary>
/// What the search is in: its <see cref="Mode"/>, and in mail, the people it's filtered by (<see cref="Filters"/>,
/// in the order they were picked: from Abena and to Kofi, one of each side) and the side a person is being picked for
/// (<see cref="Picking"/>, after "from:" or "to:"). Each change gives a new state; the window shows it.
/// </summary>
public sealed record SearchState(SearchMode Mode, MailRole? Picking, IReadOnlyList<MailFilter> Filters)
{
    /// <summary>No mode: everything is searched.</summary>
    public static SearchState Everything { get; } = new(SearchMode.All, null, []);

    /// <summary>
    /// The state after typing a mode's name and a colon (<see cref="SearchModes.Parse"/>). In mail, "from:" or
    /// "to:" (<paramref name="role"/>) starts picking a person for that side, keeping the filters there are but one
    /// of the same side, which the new one replaces; "mail:" keeps them all. Any other mode starts afresh.
    /// </summary>
    public SearchState Enter(SearchMode mode, MailRole? role)
    {
        if (mode != SearchMode.Mail) return new(mode, null, []);
        var kept = Mode == SearchMode.Mail ? Filters.Where(f => f.Role != role).ToList() : [];
        return new(mode, role, kept);
    }

    /// <summary>The state after picking a person for the side being picked for: a filter more. Unchanged if none is.</summary>
    public SearchState Pick(string name, string address) =>
        Picking is { } role ? new(Mode, null, [.. Filters, new MailFilter(role, name, address)]) : this;

    /// <summary>
    /// The state after Backspace in an empty field: the last token taken off (the one being picked for, or the last
    /// filter), then the mode. Null with no mode to leave.
    /// </summary>
    public SearchState? Back() =>
        Mode == SearchMode.All ? null
        : Picking is not null ? this with { Picking = null }
        : Filters.Count > 0 ? this with { Filters = Filters.Take(Filters.Count - 1).ToList() }
        : Everything;

    /// <summary>What the empty field says is searched: "Search mail", or who's being picked for a filter; in Run, what's run.</summary>
    public string Placeholder =>
        Mode == SearchMode.All ? "Search apps, files and settings"
        : Mode == SearchMode.Run ? "Run a program, folder, document or website"
        : Picking is not null ? "Name or email address"
        : $"Search {Lower(SearchModes.Name(Mode))}";

    /// <summary>What a screen reader says the field is, the tokens read out: "Search mail from Abena Mensah to Kofi Owusu".</summary>
    public string AccessibleName
    {
        get
        {
            var people = string.Concat(Filters.Select(f => $" {Lower(SearchModes.Name(f.Role))} {f.Name}"));
            return Picking is { } role ? $"{SearchModes.Name(Mode)}{people} {Lower(SearchModes.Name(role))}: {Placeholder}"
                : Placeholder + people;
        }
    }

    // The names are the launcher's own English words.
    private static string Lower(string name) => name.ToLowerInvariant();
}
