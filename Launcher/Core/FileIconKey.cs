namespace Launcher;

/// <summary>
/// Which icon a file or folder shows, as a key: files that look alike share one, read once. Most files show their
/// kind's icon, so every PDF shares the key ".pdf" and every plain folder <see cref="Folder"/>. Programs, shortcuts
/// and icon files each have an icon of their own, so they're keyed by path. So are folders Windows has customised
/// (Downloads, Documents, any with a desktop.ini), which it marks read-only or system.
/// </summary>
public static class FileIconKey
{
    /// <summary>Kinds of file whose icon is in the file itself, not its type.</summary>
    private static readonly HashSet<string> OwnIcon = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".url", ".ico", ".cur", ".ani", ".scr", ".cpl", ".appref-ms", ".website",
    };

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> OwnIconBySpan =
        OwnIcon.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>
    /// Set on files OneDrive (or another cloud) keeps online only: reading one downloads it
    /// (FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS), and the same for older offline files.
    /// </summary>
    private const FileAttributes OnlineOnly = (FileAttributes)0x400000 | FileAttributes.Offline;

    public const string Folder = "folder";

    /// <summary>Whether the file is kept online only, so reading it would download it.</summary>
    public static bool IsOnlineOnly(FileAttributes attributes) => (attributes & OnlineOnly) != 0;

    /// <summary>The icon's key: a kind (see <see cref="IsKind"/>) or, for a file or folder with an icon of its own, its path.</summary>
    public static string For(string path, FileAttributes attributes) =>
        HasOwn(Path.GetFileName(path.AsSpan()), attributes) ? path : Kind(Path.GetFileName(path.AsSpan()), attributes);

    /// <summary>
    /// Whether the file or folder has an icon of its own, to be read from it. A program kept online only doesn't:
    /// reading its icon would download it, so it shows its type's.
    /// </summary>
    public static bool HasOwn(ReadOnlySpan<char> name, FileAttributes attributes) =>
        (attributes & FileAttributes.Directory) != 0
            ? (attributes & (FileAttributes.ReadOnly | FileAttributes.System)) != 0
            : (attributes & OnlineOnly) == 0 && OwnIconBySpan.Contains(Path.GetExtension(name));

    /// <summary>The key for the icon every file of this kind shares: its extension (lower case, "." for none), or <see cref="Folder"/>.</summary>
    public static string Kind(ReadOnlySpan<char> name, FileAttributes attributes)
    {
        if ((attributes & FileAttributes.Directory) != 0) return Folder;
        var extension = Path.GetExtension(name);
        return extension.Length > 0 ? extension.ToString().ToLowerInvariant() : ".";
    }

    /// <summary>Whether the key is a kind, whose icon needs no file to read, rather than a path.</summary>
    public static bool IsKind(string key) => key == Folder || key.StartsWith('.');
}
