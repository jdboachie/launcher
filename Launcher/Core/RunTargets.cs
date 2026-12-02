using System.Text.RegularExpressions;

namespace Launcher;

/// <summary>What to open, and the arguments to give it: "cmd /k dir" is cmd.exe, with "/k dir".</summary>
public sealed record RunCommand(string Target, string Arguments);

/// <summary>Whether everyday search offers to run what's typed (see <see cref="RunTargets.Offer"/>).</summary>
public enum RunOffer
{
    None,

    /// <summary>Clearly a command: offered first.</summary>
    Command,

    /// <summary>
    /// A program's name, on its own or with arguments ("regedit", "cmd /k dir"): offered if nothing's found as typed,
    /// since it may start an app's name instead ("Store Microsoft": the Microsoft Store's alias is store.exe).
    /// </summary>
    Program,
}

/// <summary>
/// Finds what a command names, as Windows' Run box does: a path; a program on the PATH, by its name with or without
/// its extension ("cmd", "services.msc"); one registered in App Paths ("chrome"); or something in your home folder
/// ("Desktop"), where Run starts. What's typed has its environment variables expanded before it comes here.
/// </summary>
/// <param name="exists">Whether a file or folder is there.</param>
/// <param name="path">The folders on the PATH.</param>
/// <param name="extensions">What a program's name may leave off (PATHEXT: ".COM", ".EXE"…).</param>
/// <param name="appPath">The program registered in App Paths under a name ("chrome.exe"), or null.</param>
/// <param name="isProtocol">Whether a scheme ("ms-settings") opens something, as a registered protocol does.</param>
public sealed partial class RunTargets(
    Func<string, bool> exists,
    string home,
    IReadOnlyList<string> path,
    IReadOnlyList<string> extensions,
    Func<string, string?> appPath,
    Func<string, bool> isProtocol)
{
    /// <summary>The program <paramref name="name"/> names, on the PATH or in App Paths; null for a path, or no program.</summary>
    public string? FindProgram(string name)
    {
        if (name.Length == 0 || name.EndsWith('.') || name.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, ':', '"']) >= 0) return null;
        // A name without its extension is a program only with one of the programs' extensions: a file named just
        // "notepad" (one of Git's scripts) isn't run in Notepad's place.
        var hasExtension = Path.HasExtension(name);
        foreach (var folder in path)
        {
            var full = Path.Combine(folder, name);
            var found = hasExtension ? (exists(full) ? full : null) : extensions.Select(e => full + e.ToLowerInvariant()).FirstOrDefault(exists);
            if (found is not null) return found;
        }
        return appPath(name) ?? (hasExtension ? null : appPath(name + ".exe"));
    }

    /// <summary>
    /// What <paramref name="name"/> names: a path, a program, or something in your home folder; null if nothing. Not a
    /// name ending in a dot, which Windows would find without it ("code ." is the folder "code").
    /// </summary>
    public string? Find(string name)
    {
        if (name.Length == 0 || name.EndsWith('.')) return null;
        if (Path.IsPathFullyQualified(name)) return WithExtension(name);
        return FindProgram(name) ?? (IsRelative(name) ? WithExtension(Path.Combine(home, name)) : null);
    }

    /// <summary>
    /// Splits <paramref name="text"/> into what to open and its arguments. A quoted start is what to open; an address
    /// ("https://…", "ms-settings:display", "shell:startup") is its first word. Otherwise it's the most words from the
    /// start that name something ("C:\Program Files\Tool\tool.exe --fast"), or failing that the first word.
    /// </summary>
    public RunCommand Split(string text)
    {
        text = text.Trim();
        if (text.StartsWith('"'))
        {
            var close = text.IndexOf('"', 1);
            return close < 0
                ? new RunCommand(Found(text[1..]), "")
                : new RunCommand(Found(text[1..close]), text[(close + 1)..].Trim());
        }

        var words = Words().Matches(text);
        if (words.Count == 0) return new RunCommand("", "");
        if (Scheme(words[0].Value) is not null) return new RunCommand(words[0].Value, Rest(0));
        for (var last = words.Count - 1; last >= 0; last--)
        {
            var candidate = text[..(words[last].Index + words[last].Length)];
            if (Find(candidate) is { } found) return new RunCommand(found, Rest(last));
        }
        return new RunCommand(words[0].Value, Rest(0));

        string Rest(int last) => text[(words[last].Index + words[last].Length)..].Trim();
        string Found(string name) => Find(name) ?? name;
    }

    /// <summary>
    /// Whether everyday search offers to run <paramref name="text"/>. Clearly a command: a path (C:\…, \\server\…, or
    /// quoted), an address whose scheme opens something, or a program with its extension typed ("services.msc").
    /// Paths aren't looked for: one on the network can take seconds to answer, and running it says if it isn't
    /// there. A program's name, on its own or followed by arguments, is offered only if nothing else is found as
    /// typed: "notepad" is Notepad, among the apps, and "Store Microsoft" is the Microsoft Store, not store.exe run
    /// with "Microsoft".
    /// </summary>
    public RunOffer Offer(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return RunOffer.None;
        if (text.StartsWith('"') || IsUnc(text) || IsDrivePath(text)) return RunOffer.Command;

        var words = Words().Matches(text);
        var first = words[0].Value;
        if (Scheme(first) is { } scheme) return scheme.Equals("shell", StringComparison.OrdinalIgnoreCase) || isProtocol(scheme) ? RunOffer.Command : RunOffer.None;
        if (FindProgram(first) is null) return RunOffer.None;
        return Path.HasExtension(first) ? RunOffer.Command : RunOffer.Program;
    }

    /// <summary>The file at <paramref name="full"/>, or with one of the program extensions added; null if neither is there.</summary>
    private string? WithExtension(string full)
    {
        if (exists(full)) return full;
        if (Path.HasExtension(full)) return null;
        return extensions.Select(e => full + e.ToLowerInvariant()).FirstOrDefault(exists);
    }

    private static bool IsRelative(string name) => !Path.IsPathRooted(name);

    private static bool IsUnc(string text) => text.Length > 2 && text.StartsWith(@"\\", StringComparison.Ordinal) && text[2] != '\\';

    private static bool IsDrivePath(string text) =>
        text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && text[2] is '\\' or '/';

    /// <summary>The scheme <paramref name="word"/> starts with ("https", "ms-settings", "shell"), or null: a drive's letter isn't one.</summary>
    private static string? Scheme(string word) => SchemePattern().Match(word) is { Success: true } m ? m.Groups[1].Value : null;

    [GeneratedRegex(@"\S+")]
    private static partial Regex Words();

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.\-]+):")]
    private static partial Regex SchemePattern();
}
