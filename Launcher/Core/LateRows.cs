namespace Launcher;

/// <summary>
/// Orders rows when some come in after the list was drawn (files that took longer than the wait, emails from the
/// index). A late row may score higher than the top row you saw, but it never takes the top: Enter opens what you saw.
/// </summary>
public static class LateRows
{
    /// <summary>
    /// <paramref name="drawn"/> and <paramref name="late"/> together, best first, each late row scoring no higher than
    /// the best drawn row. Sorting is stable, so a drawn row wins a tie, and late rows held back to the same score keep
    /// their own order. With nothing drawn, late rows aren't held back.
    /// </summary>
    public static List<T> Order<T>(IEnumerable<(T Row, double Score)> drawn, IEnumerable<(T Row, double Score)> late)
    {
        var settled = drawn.ToList();
        var top = settled.Count > 0 ? settled.Max(r => r.Score) : double.MaxValue;
        return settled
            .Concat(late.OrderByDescending(r => r.Score).Select(r => (r.Row, Score: Math.Min(r.Score, top))))
            .OrderByDescending(r => r.Score)
            .Select(r => r.Row)
            .ToList();
    }
}
