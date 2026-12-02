namespace Launcher;

/// <summary>
/// The commands run lately, as Windows' Run box keeps them, so the launcher's Run and Windows' list the same ones. Run
/// keeps them in the registry (Explorer\RunMRU): each under a letter, a to z, ending "\1"; and the letters, newest
/// first, in MRUList ("cab"). Read from those values; a command run gives the values to write back.
/// </summary>
public sealed class RunHistory
{
    /// <summary>What Run puts after each command.</summary>
    public const string Ending = @"\1";

    private const string Letters = "abcdefghijklmnopqrstuvwxyz";

    /// <summary>A command written back: its letter, the value under it, and the letters' new order.</summary>
    public sealed record Change(string Letter, string Value, string Order);

    private readonly string _order;
    private readonly List<(string Letter, string Command)> _commands;

    public RunHistory(string? order, IReadOnlyDictionary<string, string> values)
    {
        _order = order ?? "";
        _commands = _order.Select(c => c.ToString())
            .Where(values.ContainsKey)
            .Select(l => (l, values[l].EndsWith(Ending, StringComparison.Ordinal) ? values[l][..^Ending.Length] : values[l]))
            .Where(c => c.Item2.Length > 0)
            .ToList();
    }

    /// <summary>The commands, newest first.</summary>
    public IReadOnlyList<string> Commands => _commands.Select(c => c.Command).ToList();

    /// <summary>
    /// The commands that start with what's typed, newest first, as Run's box suggests them; not one that is what's
    /// typed, which is run as it is.
    /// </summary>
    public List<string> Starting(string typed)
    {
        var trimmed = typed.Trim();
        return _commands.Select(c => c.Command)
            .Where(c => c.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase) && !c.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Notes <paramref name="command"/> run: one run before keeps its letter and goes first; a new one takes a letter
    /// no command has, or with every letter taken, the oldest command's.
    /// </summary>
    public Change Add(string command)
    {
        command = command.Trim();
        var letter = _commands.FirstOrDefault(c => c.Command.Equals(command, StringComparison.OrdinalIgnoreCase)).Letter
            ?? Letters.Select(c => c.ToString()).FirstOrDefault(l => !_order.Contains(l, StringComparison.Ordinal))
            ?? _order[^1].ToString();
        return new Change(letter, command + Ending, letter + _order.Replace(letter, "", StringComparison.Ordinal));
    }
}
