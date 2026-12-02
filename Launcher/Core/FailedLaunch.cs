namespace Launcher;

/// <summary>
/// Something picked that couldn't be opened, said on its own row (see <see cref="LaunchFailure"/>): that row leads the
/// list, marked, with why, while the search it's shown in stays as it is. Typing changes the search, and it goes.
/// </summary>
/// <param name="Id">The row's.</param>
/// <param name="Message">Why, under its name.</param>
/// <param name="State">The search it's shown in.</param>
/// <param name="Query">What's typed there.</param>
public sealed record FailedLaunch(string Id, string Message, SearchState State, string Query)
{
    /// <summary>
    /// Where a failure is said. Soon after the launch (<paramref name="atOnce"/>), with the launcher closed, it comes
    /// back to the search it was picked from (<paramref name="pickedFrom"/>), so a mistyped command is there to fix.
    /// Open, it's said in the search you're in (<paramref name="now"/>). Later, you've moved on: it leads the empty
    /// list the next time the launcher opens.
    /// </summary>
    public static FailedLaunch Of(string id, string message, bool atOnce, bool open,
        (SearchState State, string Query) pickedFrom, (SearchState State, string Query) now)
    {
        var (state, query) = open ? now : atOnce ? pickedFrom : (SearchState.Everything, "");
        return new FailedLaunch(id, message, state, query.Trim());
    }

    /// <summary>Whether it's said in <paramref name="state"/> with <paramref name="query"/> typed: the search it was put in.</summary>
    public bool Shows(SearchState state, string query) =>
        state.Mode == State.Mode && state.Picking == State.Picking && state.Filters.SequenceEqual(State.Filters)
        && query.Trim() == Query;

    /// <summary><paramref name="rows"/> led by the failed one (<paramref name="failed"/>), in place of its own row there.</summary>
    public static List<T> Lead<T>(IEnumerable<T> rows, T failed, Func<T, string> idOf, string id) =>
        [failed, .. rows.Where(r => idOf(r) != id)];
}
