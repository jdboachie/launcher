namespace Launcher;

/// <summary>Which folders file search goes into: the configured folders, minus hidden ones, dot folders and those named to skip.</summary>
public sealed class FileScope
{
    private readonly HashSet<string> _skip;

    public FileScope(FileSearchSettings settings)
    {
        Roots = settings.Folders
            .Select(f => Environment.ExpandEnvironmentVariables(f.Trim()))
            .Where(f => f.Length > 0 && Path.IsPathFullyQualified(f))
            .Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _skip = new HashSet<string>(settings.SkipFolders, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The folders searched, as full paths.</summary>
    public IReadOnlyList<string> Roots { get; }

    /// <summary>Whether to leave out a folder named <paramref name="name"/>, with these attributes.</summary>
    public bool SkipsFolder(ReadOnlySpan<char> name, FileAttributes attributes) =>
        (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || SkipsName(name);

    /// <summary>
    /// Whether <paramref name="path"/> is in a left-out folder: one of the folders between it and its root has a
    /// name to skip. For changes reported by a watcher, which come with a path but not every folder's attributes.
    /// </summary>
    public bool SkipsPath(string path)
    {
        var root = RootOf(path);
        if (root is null) return true;
        var relative = path.AsSpan(root.Length).TrimStart(Path.DirectorySeparatorChar);
        // Every folder on the way, not the item itself: a file named "build" is still found.
        foreach (var range in relative.Split(Path.DirectorySeparatorChar))
        {
            if (range.End.GetOffset(relative.Length) == relative.Length) break;
            if (SkipsName(relative[range])) return true;
        }
        return false;
    }

    /// <summary>The root <paramref name="path"/> is in, or null if it's in none.</summary>
    public string? RootOf(string path) =>
        Roots.Where(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase) &&
                         (path.Length == r.Length || path[r.Length] == Path.DirectorySeparatorChar))
             .MaxBy(r => r.Length);

    private bool SkipsName(ReadOnlySpan<char> name) =>
        (name.Length > 0 && name[0] == '.') || _skip.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name);
}
