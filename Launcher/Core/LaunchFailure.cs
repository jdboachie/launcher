namespace Launcher;

/// <summary>
/// What to say when something picked in the launcher couldn't be opened, on its row (see <see cref="FailedLaunch"/>).
/// The launcher is already out of the way by then, so without this a failure would look like nothing happening.
/// </summary>
public static class LaunchFailure
{
    /// <summary>
    /// How long after the launch a failure brings the launcher back to say so. Later than this you've moved on, and
    /// the launcher jumping up would be out of the blue, so it's said the next time the launcher opens instead.
    /// </summary>
    public static readonly TimeSpan AtOnceWithin = TimeSpan.FromSeconds(5);

    private const int FileNotFound = 2, PathNotFound = 3, AccessDenied = 5, Cancelled = 1223, NoAssociation = 1155;

    /// <summary>
    /// What's said for <paramref name="name"/> failing with Windows error <paramref name="error"/>; null for
    /// a failure you chose (you cancelled the administrator prompt).
    /// </summary>
    public static string? Message(string name, int? error) => error switch
    {
        Cancelled => null,
        FileNotFound or PathNotFound => $"“{name}” has been moved or deleted",
        NoAssociation => $"Nothing is set to open “{name}”",
        AccessDenied => $"You don't have access to “{name}”",
        _ => $"Couldn't open “{name}”",
    };

    /// <summary>
    /// What's said for a command typed in Run failing: one that isn't found was most likely mistyped, not
    /// moved, as a file picked from the list would have been. Otherwise as <see cref="Message"/>.
    /// </summary>
    public static string? RunMessage(string command, int? error) =>
        error is FileNotFound or PathNotFound ? $"Couldn't find “{command}”. Check the name and try again." : Message(command, error);

    /// <summary>The Windows error in an HRESULT made from one (facility 7, FACILITY_WIN32); null for any other.</summary>
    public static int? ErrorOf(int hresult) => (hresult & 0xFFFF0000) == 0x80070000 ? hresult & 0xFFFF : null;

    /// <summary>Whether a failure <paramref name="sinceLaunch"/> after the launch brings the launcher back to say so.</summary>
    public static bool ShowsAtOnce(TimeSpan sinceLaunch) => sinceLaunch <= AtOnceWithin;
}
