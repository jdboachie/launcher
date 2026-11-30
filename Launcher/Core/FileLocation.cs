namespace Launcher;

/// <summary>A SharePoint site Microsoft 365 knows: its address and, where it says, its title ("Facilities Global").</summary>
public sealed record CloudSite(string Url, string? Title)
{
    /// <summary>A site's title, from where Microsoft 365 says a document is ("SharePoint - Facilities Global"); null if it doesn't say.</summary>
    public static string? TitleFrom(string? where) =>
        where is not null && where.StartsWith("SharePoint - ", StringComparison.OrdinalIgnoreCase) && where[13..].Trim() is { Length: > 0 } title
            ? title
            : null;
}

/// <summary>
/// Where a file or folder is, for the second line of its row, written as Windows writes a path
/// ("Code\at\autoclock"). Your own folder is where most paths start, so it's left out; OneDrive and SharePoint sites
/// are named, since they're somewhere else ("Facilities Global\Records"). The row reads it nearest first: the folder
/// it's in (<see cref="Folder"/>), then where that is (<see cref="Within"/>).
/// </summary>
public sealed record FileLocation(string Path)
{
    /// <summary>The folder it's in: the path's last part ("autoclock").</summary>
    public string Folder => Path[(Path.LastIndexOf('\\') + 1)..];

    /// <summary>Where that folder is: the rest of the path ("Code\at"), or "" if it's a place of its own.</summary>
    public string Within => Path.LastIndexOf('\\') is >= 0 and var at ? Path[..at] : "";

    /// <summary>
    /// <see cref="Within"/> written shorter, longest first, for a line too narrow for it. Read nearest first, its end is
    /// the part next to the folder, so its middle folders give way one at a time, keeping where it starts and, longest,
    /// where it ends ("Facilities Global\…\Space Management\Records", then "Facilities Global\…\Records").
    /// </summary>
    public IEnumerable<string> WithinShortenings()
    {
        var within = Within;
        yield return within;
        var parts = within.Split('\\');
        for (var keep = parts.Length - 2; keep >= 1; keep--)
            yield return string.Join('\\', [parts[0], "…", .. parts[^keep..]]);
    }

    /// <summary>
    /// Where <paramref name="target"/> (a path, or the web address of a document in the cloud) is. OneDrive's folders
    /// on this PC are usually in your own folder, so they're looked for first. A file right in your folder is in it,
    /// by its name ("jo"). For a document in the cloud, <paramref name="place"/> is where Microsoft 365 says it is, and
    /// <paramref name="sites"/> the SharePoint sites it knows (see <see cref="OfWeb"/>).
    /// </summary>
    public static FileLocation Of(string target, string home, IReadOnlyList<string> oneDrives, IReadOnlyList<string> roots,
        string? place = null, IReadOnlyList<CloudSite>? sites = null)
    {
        if (OfficeRecent.IsWeb(target)) return OfWeb(target, place, sites ?? []);
        var folder = System.IO.Path.GetDirectoryName(target) ?? "";
        foreach (var oneDrive in oneDrives.OrderByDescending(o => o.Length))
            if (Inside(folder, oneDrive) is { } inOneDrive) return new FileLocation(Join(Name(oneDrive), inOneDrive));
        if (Inside(folder, home) is { } inHome) return new FileLocation(inHome.Length > 0 ? inHome : Name(home));
        foreach (var root in roots.OrderByDescending(r => r.Length))
            if (Inside(folder, root) is { } inRoot) return new FileLocation(Join(Name(root), inRoot));
        return new FileLocation(folder.TrimEnd('\\'));
    }

    /// <summary>
    /// A document in the cloud, by its address.
    /// <list type="bullet">
    /// <item>OneDrive's are under "/personal/{owner}/Documents/", OneDrive's top. It's named as Microsoft 365 names it
    /// ("Amos's OneDrive"), since the address only spells the owner's sign-in; failing that, "OneDrive".</item>
    /// <item>A SharePoint site's are under its address ("/sites/global/facilities/"), then its library. The site is
    /// named by its title, if it's known, or the end of its address; its default library ("Shared Documents"), which
    /// every site has, is left out.</item>
    /// <item>Loop's are "Loop": their addresses are IDs.</item>
    /// </list>
    /// Microsoft 365 sometimes names a place by its server's address ("loop.cloud.microsoft"); that's no name, and
    /// isn't used.
    /// </summary>
    private static FileLocation OfWeb(string url, string? place, IReadOnlyList<CloudSite> sites)
    {
        var named = RealName(place);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return new FileLocation(named ?? "");
        var parts = Segments(uri).SkipLast(1).ToList();
        var host = uri.Host;
        if (host.EndsWith("-my.sharepoint.com", StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Count >= 2 && Is(parts[0], "personal")) parts.RemoveRange(0, 2);
            if (parts.Count >= 1 && Is(parts[0], "Documents")) parts.RemoveAt(0);
            return new FileLocation(Join(named ?? "OneDrive", string.Join('\\', parts)));
        }
        if (host.EndsWith(".sharepoint.com", StringComparison.OrdinalIgnoreCase))
        {
            int siteLength;
            string? title = CloudSite.TitleFrom(place);
            if (sites.Where(s => IsUnder(parts, s.Url)).MaxBy(s => s.Url.Length) is { } site)
            {
                siteLength = Uri.TryCreate(site.Url, UriKind.Absolute, out var siteUri) ? Segments(siteUri).Count : 0;
                title ??= site.Title;
            }
            else if (parts.Count >= 2 && (Is(parts[0], "sites") || Is(parts[0], "teams")))
            {
                // A subsite's address goes on ("/sites/global/facilities/"): it ends where its library starts.
                var library = parts.FindIndex(2, IsDefaultLibrary);
                siteLength = library > 0 ? library : 2;
            }
            else
            {
                siteLength = 0;
            }
            var name = title ?? (siteLength > 0 ? Slug(parts[siteLength - 1]) : "SharePoint");
            var folders = parts.Skip(siteLength).ToList();
            if (folders.Count > 0 && IsDefaultLibrary(folders[0])) folders.RemoveAt(0);
            return new FileLocation(Join(name, string.Join('\\', folders)));
        }
        if (host.Equals("loop.cloud.microsoft", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".loop.microsoft.com", StringComparison.OrdinalIgnoreCase))
            return new FileLocation("Loop");
        return new FileLocation(Join(named ?? host, string.Join('\\', parts)));
    }

    /// <summary>An address's path, part by part, read ("Shared Documents", not "Shared%20Documents").</summary>
    private static List<string> Segments(Uri uri) =>
        uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToList();

    /// <summary>Whether folders <paramref name="parts"/> are in the site at <paramref name="siteUrl"/>.</summary>
    private static bool IsUnder(List<string> parts, string siteUrl)
    {
        if (!Uri.TryCreate(siteUrl, UriKind.Absolute, out var site)) return false;
        var siteParts = Segments(site);
        return siteParts.Count > 0 && siteParts.Count <= parts.Count && siteParts.Select((p, i) => Is(p, parts[i])).All(same => same);
    }

    private static bool IsDefaultLibrary(string part) => Is(part, "Shared Documents") || Is(part, "Documents");

    /// <summary>A place's name, unless it's a server's address ("loop.cloud.microsoft") or just the service ("SharePoint").</summary>
    private static string? RealName(string? place) =>
        string.IsNullOrWhiteSpace(place) || Is(place, "SharePoint") || place.StartsWith("SharePoint - ", StringComparison.OrdinalIgnoreCase)
            || (!place.Contains(' ') && place.Contains('.'))
            ? null
            : place;

    /// <summary>A site named by its address, written as a name: "facilities" is "Facilities", "hr-team" is "Hr team".</summary>
    private static string Slug(string part)
    {
        var words = part.Replace('-', ' ').Replace('_', ' ').Trim();
        return words.Length == 0 ? part : char.ToUpper(words[0]) + words[1..];
    }

    /// <summary>The part of <paramref name="folder"/> inside <paramref name="root"/> ("" for the root itself); null if it's not in it.</summary>
    private static string? Inside(string folder, string root)
    {
        root = root.TrimEnd('\\');
        if (root.Length == 0 || !folder.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        if (folder.Length == root.Length) return "";
        return folder[root.Length] == '\\' ? folder[(root.Length + 1)..] : null;
    }

    private static string Name(string folder) => System.IO.Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } name ? name : folder;

    private static string Join(string first, string rest) => rest.Length > 0 ? $"{first}\\{rest}" : first;

    private static bool Is(string part, string name) => part.Equals(name, StringComparison.OrdinalIgnoreCase);
}
