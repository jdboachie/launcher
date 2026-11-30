namespace Launcher;

/// <summary>
/// A web search for what was typed, offered when nothing else matches, so a search never ends with nothing to do.
/// The address comes from the <c>WebSearch</c> setting: a search page's address with <c>%s</c> where the words go.
/// </summary>
public static class WebSearch
{
    public const string Placeholder = "%s";

    /// <summary>The address that searches for <paramref name="query"/>, or null if the setting has no <c>%s</c> (or is empty: turned off).</summary>
    public static string? Url(string? template, string query)
    {
        var words = query.Trim();
        if (string.IsNullOrWhiteSpace(template) || words.Length == 0 || !template.Contains(Placeholder, StringComparison.Ordinal)) return null;
        var url = template.Replace(Placeholder, Uri.EscapeDataString(words), StringComparison.Ordinal);
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
    }

    /// <summary>Which site searches, for the row: the address's host, without "www." ("google.com").</summary>
    public static string Site(string url)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }
}
