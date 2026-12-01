namespace Launcher;

/// <summary>
/// What the launcher says about its results: in the middle of an empty list, and in the footer. A search that failed
/// says so; it never passes for one that found nothing.
/// </summary>
public static class ResultsStatus
{
    /// <summary>
    /// What an empty list says: why a search failed (<paramref name="failure"/>), or "No results" for what's typed;
    /// null with rows to show, or with nothing typed and nothing failed.
    /// </summary>
    public static string? Empty(int rows, string query, string? failure) =>
        rows > 0 ? null
        : failure ?? (query.Trim().Length > 0 ? "No results" : null);

    /// <summary>
    /// The footer's notice, the most pressing first: what just failed; a standing <paramref name="problem"/> (the
    /// hotkey taken); what's being waited on (<paramref name="busy"/>); the first read of the apps. Else empty.
    /// </summary>
    public static string Footer(string problem, string? failure, string? busy, bool hasApps) =>
        !string.IsNullOrEmpty(failure) ? failure
        : problem.Length > 0 ? problem
        : !string.IsNullOrEmpty(busy) ? busy
        : hasApps ? ""
        : "Reading apps…";
}
