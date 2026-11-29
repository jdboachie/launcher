namespace Launcher;

/// <summary>A document or folder Office has opened lately, from its list (see <see cref="OfficeRecent"/>).</summary>
public sealed record RecentDocument(string Name, string Target, bool IsFolder, DateTime Opened)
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
    /// The document an internet shortcut's text leads to, named as its address names it: the last part, decoded
    /// ("Kumasi Seating Arrangement.xlsx"). An address ending in a slash is a folder. Null if there's no web address.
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
        var name = Uri.UnescapeDataString(path.TrimEnd('/').Split('/')[^1]);
        return name.Length == 0 ? null : new RecentDocument(name, url, IsFolder: path.EndsWith('/'), opened);
    }

    /// <summary>Where a document in the cloud is, for its row: "SharePoint" or "OneDrive", then its last two folders.</summary>
    public static string Location(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "";
        var host = uri.Host;
        var service = host.EndsWith("-my.sharepoint.com", StringComparison.OrdinalIgnoreCase) ? "OneDrive"
            : host.EndsWith(".sharepoint.com", StringComparison.OrdinalIgnoreCase) ? "SharePoint"
            : host;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var folders = parts[..^1].Select(Uri.UnescapeDataString).ToArray();
        var shown = folders.Length <= 2 ? string.Join('\\', folders) : "…\\" + string.Join('\\', folders[^2..]);
        return shown.Length == 0 ? service : $"{service} · {shown}";
    }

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
