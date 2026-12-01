namespace Launcher;

/// <summary>
/// A document or folder opened, edited or shared lately: from Office's list (see <see cref="OfficeRecent"/>), or
/// Microsoft 365's as File Explorer's Home shows it. Home also says where it is (<paramref name="Where"/>, "Amos's
/// OneDrive"), what happened to it (<paramref name="Activity"/>, "Amos edited this") and, for one in SharePoint, the
/// address of its site (<paramref name="Site"/>). A document in the cloud is named by its title, without its type's
/// extension, as Office and Start name it; its icon says what type it is.
/// </summary>
public sealed record RecentDocument(string Name, string Target, bool IsFolder, DateTime Opened, string? Where = null,
    string? Activity = null, string? Site = null)
{
    public FileAttributes Attributes => IsFolder ? FileAttributes.Directory : FileAttributes.Normal;
}

/// <summary>
/// The documents Office's desktop apps have opened lately, the ones in their File › Open › Recent list. That
/// includes documents that live only in OneDrive or SharePoint, which no folder on this PC has: Office keeps a
/// shortcut to each in %APPDATA%\Microsoft\Office\Recent, an internet shortcut (.url) for one in the cloud and a
/// shortcut (.lnk) for one on disk. They're few, so they're searched by going through them all.
/// </summary>
public static class OfficeRecent
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Office", "Recent");

    /// <summary>Whether <paramref name="target"/> is a web address (a document in the cloud) rather than a path.</summary>
    public static bool IsWeb(string target) =>
        target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The document an internet shortcut's text leads to, named as its address names it: the last part, decoded and
    /// without its extension ("Kumasi Seating Arrangement"). An address ending in a slash is a folder. Null if there's
    /// no web address.
    /// </summary>
    public static RecentDocument? FromInternetShortcut(string text, DateTime opened)
    {
        string? url = null;
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) url = trimmed[4..].Trim();
        }
        if (url is null || !IsWeb(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var path = uri.AbsolutePath;
        var isFolder = path.EndsWith('/');
        var name = Uri.UnescapeDataString(path.TrimEnd('/').Split('/')[^1]);
        if (!isFolder) name = Path.GetFileNameWithoutExtension(name);
        return name.Length == 0 ? null : new RecentDocument(name, url, isFolder, opened);
    }

    /// <summary>
    /// The documents in both lists, each once: one in both is the same document at the same address (or path). The
    /// first list's details win where it has them; it was opened when either list says it was, last.
    /// </summary>
    public static List<RecentDocument> Merge(IEnumerable<RecentDocument> first, IEnumerable<RecentDocument> second)
    {
        var merged = new Dictionary<string, RecentDocument>(StringComparer.OrdinalIgnoreCase);
        foreach (var document in first.Concat(second))
        {
            var key = Key(document.Target);
            merged[key] = merged.TryGetValue(key, out var known)
                ? known with
                {
                    Opened = known.Opened > document.Opened ? known.Opened : document.Opened,
                    Where = known.Where ?? document.Where,
                    Activity = known.Activity ?? document.Activity,
                    Site = known.Site ?? document.Site,
                }
                : document;
        }
        return [.. merged.Values];
    }

    /// <summary>
    /// What a document is known by, whichever list it's from: its address without the query that says how to show it
    /// ("?web=1") and with its escapes read, or its path.
    /// </summary>
    private static string Key(string target) =>
        IsWeb(target) && Uri.TryCreate(target, UriKind.Absolute, out var uri)
            ? Uri.UnescapeDataString(uri.GetLeftPart(UriPartial.Path)).TrimEnd('/')
            : target;

    /// <summary>The address of the folder a document in the cloud is in.</summary>
    public static string ParentUrl(string url)
    {
        var trimmed = url.TrimEnd('/');
        return trimmed[..(trimmed.LastIndexOf('/') + 1)];
    }

    /// <summary>
    /// How to open a document in the cloud in its Office desktop app, rather than the browser: an Office URI
    /// ("ms-excel:ofe|u|https://…", open for editing). Null if no Office app opens its type.
    /// </summary>
    public static string? DesktopUri(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var scheme = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() switch
        {
            ".docx" or ".doc" or ".docm" or ".dotx" or ".dot" or ".dotm" or ".rtf" or ".odt" => "ms-word",
            ".xlsx" or ".xls" or ".xlsm" or ".xlsb" or ".xltx" or ".xltm" or ".ods" => "ms-excel",
            ".pptx" or ".ppt" or ".pptm" or ".ppsx" or ".pps" or ".potx" or ".odp" => "ms-powerpoint",
            ".vsdx" or ".vsd" or ".vsdm" => "ms-visio",
            _ => null,
        };
        return scheme is null ? null : $"{scheme}:ofe|u|{url}";
    }

    /// <summary>
    /// The <paramref name="limit"/> documents opened most lately, newest first: what files mode shows before anything's
    /// typed, as Office's Home lists them.
    /// </summary>
    public static List<FileHit> Newest(IReadOnlyList<RecentDocument> documents, int limit) =>
        documents.OrderByDescending(d => d.Opened)
            .Take(limit)
            .Select(d => new FileHit(d.Target, d.Name, d.Attributes, d.Opened, 0))
            .ToList();

    /// <summary>The documents whose names match <paramref name="query"/>, scored as the file index scores its names.</summary>
    public static List<FileHit> Search(IReadOnlyList<RecentDocument> documents, string query, DateTime now,
        Func<string, double>? bonus = null)
    {
        var tokens = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hits = new List<FileHit>();
        if (tokens.Length == 0) return hits;
        foreach (var document in documents)
        {
            var score = FileMatch.Score(tokens, document.Name);
            if (score <= 0) continue;
            hits.Add(new FileHit(document.Target, document.Name, document.Attributes, document.Opened,
                score + FileIndex.Recency(document.Opened, now) + (bonus?.Invoke(document.Target) ?? 0) - FileIndex.FilePenalty));
        }
        return hits;
    }
}
