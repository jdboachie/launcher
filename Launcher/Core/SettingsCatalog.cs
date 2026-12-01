using System.Xml;
using System.Xml.Linq;

namespace Launcher;

public enum SettingKind
{
    /// <summary>A page of the Settings app.</summary>
    Page,

    /// <summary>A setting on a page, as Settings' own search finds it ("Night light", on Display).</summary>
    Setting,

    /// <summary>An item or task in Control Panel.</summary>
    ControlPanel,
}

/// <summary>
/// A Settings icon, as Start shows it: a <paramref name="Glyph"/> in an icon font. <paramref name="Font"/> is the
/// font's name ("Segoe Fluent Icons"), or for one that isn't installed, its file and name
/// ("C:\Windows\…\SettingsIcons.ttf#Settings Fluent Icons").
/// </summary>
public sealed record SettingIcon(string Glyph, string Font);

/// <summary>
/// A place in Settings or Control Panel that search can find. <paramref name="Target"/> opens it: an
/// <c>ms-settings:</c> address, or Control Panel's shell path. <paramref name="Words"/> are other words it's found
/// by. <paramref name="Detail"/> is where it is, for its row: its path within Settings, as a file's folder is a path
/// ("System" for the Display page, "System\Display" for a setting on it; empty at Settings' top), or "Control Panel".
/// <paramref name="Icon"/> is its glyph, for Settings' pages and settings (Control Panel's items have icons of their
/// own, read from the shell).
/// </summary>
public sealed record SettingEntry(string Id, string Name, string Target, string Detail, SettingKind Kind, string[] Words, SettingIcon? Icon = null);

/// <summary>
/// A setting from Windows' Settings search data: its name and keywords in the user's language, the pages it's on,
/// and its icon.
/// </summary>
public sealed record WindowsSetting(string Id, string Name, string[] Keywords, string[] PageIds, SettingIcon? Icon = null);

/// <summary>
/// What Settings search covers: the pages (<see cref="SettingsPages"/>) and the settings on them, as Windows' own
/// search knows them. Windows keeps that in %WINDIR%\ImmersiveControlPanel\Settings\AllSystemSettings_{…}.xml,
/// a list of about a thousand settings, each naming the pages it's on and, as resource references, its name and the
/// words it's found by (Start's search and the Settings app's read the same list). The file isn't documented, so
/// everything here copes with it changing or going: what can't be read is left out, and the pages remain.
/// </summary>
public static class SettingsCatalog
{
    /// <summary>
    /// The settings in Windows' search data, named by <paramref name="resolve"/>, which reads a resource reference
    /// ("@{windows?ms-resource://…}") in the user's language. Only settings on Settings app pages: Control Panel's
    /// are read from the shell instead, which also knows which of them this PC has.
    /// </summary>
    public static List<WindowsSetting> ParseSearchData(string xml, Func<string, string?> resolve)
    {
        var settings = new List<WindowsSetting>();
        XElement root;
        try
        {
            root = XDocument.Parse(xml).Root ?? new XElement("PCSettings");
        }
        catch (XmlException)
        {
            return settings;
        }

        foreach (var content in root.Elements("SearchableContent"))
        {
            var id = content.Element("Filename")?.Value.Trim();
            var pageIds = (content.Element("SettingIdentity")?.Descendants("PageID") ?? [])
                .Select(p => p.Value.Trim())
                .Where(p => p.StartsWith("SettingsPage", StringComparison.Ordinal))
                .Distinct()
                .ToArray();
            if (string.IsNullOrEmpty(id) || pageIds.Length == 0) continue;

            var information = content.Element("SettingInformation");
            var name = Text(information?.Element("Description")?.Value, resolve);
            if (name is null) continue;
            // A few end in a full stop ("Display settings."), as a sentence would; names don't.
            if (name.EndsWith('.') && !name.EndsWith("..", StringComparison.Ordinal)) name = name[..^1];
            var keywords = new[] { "HighKeywords", "Keywords" }
                .Select(k => Text(information?.Element(k)?.Value, resolve))
                .OfType<string>()
                .SelectMany(k => k.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            settings.Add(new WindowsSetting(id, name, keywords, pageIds, Icon(content.Element("ApplicationInformation"))));
        }
        return settings;
    }

    /// <summary>A setting's glyph and the font it's in, which may be a file of the Settings app's own (FontFilePath).</summary>
    private static SettingIcon? Icon(XElement? information)
    {
        var glyph = information?.Element("Glyph")?.Value;
        var font = information?.Element("FontFamily")?.Value.Trim();
        if (string.IsNullOrEmpty(glyph) || string.IsNullOrEmpty(font)) return null;
        var file = information?.Element("FontFilePath")?.Value.Trim();
        return new SettingIcon(glyph, string.IsNullOrEmpty(file) ? font : $"{Environment.ExpandEnvironmentVariables(file)}#{font}");
    }

    /// <summary>
    /// A field's text: as it is, or what its resource reference reads. "@@a@b" is a list of references, read as
    /// one ";"-separated string, the way keywords are.
    /// </summary>
    private static string? Text(string? value, Func<string, string?> resolve)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (!value.StartsWith('@')) return value;
        if (value.StartsWith("@@", StringComparison.Ordinal))
        {
            var parts = value[2..].Split('@', StringSplitOptions.RemoveEmptyEntries).Select(p => resolve("@" + p)).OfType<string>();
            var joined = string.Join(';', parts);
            return joined.Length > 0 ? joined : null;
        }
        var text = resolve(value)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>
    /// Settings' pages, then the settings on them that open one of those pages, named as Windows' search names them.
    /// A setting with a name already taken (a page's, or another setting's) is left out, so no two rows read alike.
    /// A page has the icon its settings share: Windows gives every setting on a page the page's glyph.
    /// </summary>
    public static List<SettingEntry> Build(IReadOnlyList<SettingsPage> pages, IReadOnlyList<WindowsSetting> settings)
    {
        var byPageId = new Dictionary<string, SettingsPage>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
            foreach (var pageId in page.PageIds) byPageId.TryAdd(pageId, page);

        var icons = new Dictionary<SettingsPage, Dictionary<SettingIcon, int>>(ReferenceEqualityComparer.Instance);
        foreach (var setting in settings)
        {
            if (setting.Icon is null) continue;
            foreach (var page in setting.PageIds.Select(byPageId.GetValueOrDefault).OfType<SettingsPage>().Distinct())
            {
                var counts = icons.TryGetValue(page, out var found) ? found : icons[page] = [];
                counts[setting.Icon] = counts.GetValueOrDefault(setting.Icon) + 1;
            }
        }

        var entries = new List<SettingEntry>();
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var page in pages)
        {
            var icon = icons.TryGetValue(page, out var counts) ? counts.MaxBy(c => c.Value).Key : null;
            entries.Add(new SettingEntry(page.Uri, page.Name, page.Uri, page.Area, SettingKind.Page, page.Words, icon));
            names.Add(page.Name);
        }

        foreach (var setting in settings)
        {
            var page = setting.PageIds.Select(id => byPageId.GetValueOrDefault(id)).FirstOrDefault(p => p is not null);
            if (page is null || !names.Add(setting.Name)) continue;
            // A setting is on a page, which may be in an area: "System\Display", as a page is in "System".
            var where = page.Area.Length > 0 ? $@"{page.Area}\{page.Name}" : page.Name;
            entries.Add(new SettingEntry("setting:" + setting.Id, setting.Name, page.Uri, where, SettingKind.Setting,
                setting.Keywords, setting.Icon));
        }
        return entries;
    }
}

/// <summary>
/// Searches <see cref="SettingEntry"/>s by name, and by their other words. Names are scored as file names are
/// (<see cref="FileMatch"/>), but only where a typed word starts a word: across a thousand settings, a match inside
/// a word ("do" in "Windows") is noise. What's typed is also matched whole, so "night light" finds Night light first.
/// </summary>
public sealed class SettingsSearch
{
    /// <summary>Ranked as files and commands are: below an app that matches as well; a setting, below its page.</summary>
    public const double Penalty = FileIndex.FilePenalty;
    public const double SettingPenalty = Penalty + 1;

    /// <summary>A page found by one of its other words ("brightness" → Display) ranks a tier below one found by name.</summary>
    public const double WordPenalty = 100;

    /// <summary>
    /// A setting found by one of Windows' keywords ranks below every setting found by name: Windows gives settings
    /// many loose keywords ("bluetooth" for Mono audio).
    /// </summary>
    public const double KeywordPenalty = 300;

    /// <summary>
    /// Settings, unlike pages and Control Panel, are searched from this many letters typed: two letters start words
    /// in hundreds of their names.
    /// </summary>
    public const int SettingMinLength = 3;

    private readonly SettingEntry[] _entries;
    private readonly string[] _lowerNames;
    private readonly string[][] _lowerWords;

    public SettingsSearch(IEnumerable<SettingEntry> entries)
    {
        _entries = entries.ToArray();
        _lowerNames = Array.ConvertAll(_entries, e => e.Name.ToLowerInvariant());
        _lowerWords = Array.ConvertAll(_entries, e => Array.ConvertAll(e.Words, w => w.ToLowerInvariant()));
    }

    public int Count => _entries.Length;

    /// <summary>Every entry, as settings mode lists them before anything's typed: the most used first (<paramref name="bonus"/>), then A to Z.</summary>
    public List<SettingEntry> All(Func<string, double>? bonus = null) =>
        _entries.OrderByDescending(e => bonus?.Invoke(e.Id) ?? 0)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>
    /// The best <paramref name="max"/> matches, best first, with <paramref name="bonus"/> (for use) in their scores.
    /// Settings (not pages) are searched from <paramref name="settingMinLength"/> letters: in everything, from
    /// <see cref="SettingMinLength"/>; in settings mode, which lists nothing else, from one.
    /// </summary>
    public List<(SettingEntry Entry, double Score)> Search(string query, int max, Func<string, double>? bonus = null,
        int settingMinLength = SettingMinLength)
    {
        var tokens = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hits = new List<(SettingEntry Entry, double Score)>();
        if (tokens.Length == 0) return hits;
        var whole = string.Join(' ', tokens);
        var settings = whole.Length >= settingMinLength;

        for (var i = 0; i < _entries.Length; i++)
        {
            var entry = _entries[i];
            var isSetting = entry.Kind == SettingKind.Setting;
            if (isSetting && !settings) continue;
            var score = Score(tokens, whole, entry.Name, _lowerNames[i]);
            var wordPenalty = isSetting ? KeywordPenalty : WordPenalty;
            for (var w = 0; w < entry.Words.Length; w++)
            {
                var word = Score(tokens, whole, entry.Words[w], _lowerWords[i][w]);
                if (word > 0) score = Math.Max(score, word - wordPenalty);
            }
            if (score <= 0) continue;
            hits.Add((entry, score + (bonus?.Invoke(entry.Id) ?? 0) - (isSetting ? SettingPenalty : Penalty)));
        }

        return hits
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Entry.Name.Length)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// The name is what's typed, or starts with it; else <see cref="FileMatch"/>'s score, kept only if a typed word
    /// starts a word (a word's prefix, every word in order). File names are matched word by word, so it doesn't
    /// rank a whole name typed out above any other with those words.
    /// </summary>
    private static double Score(string[] tokens, string whole, string name, string lower)
    {
        if (lower == whole) return Matcher.Exact;
        if (lower.StartsWith(whole, StringComparison.Ordinal)) return Matcher.Prefix - Math.Min(lower.Length - whole.Length, 50);
        var score = FileMatch.Score(tokens, name, lower);
        return score >= Matcher.Words ? score : 0;
    }
}
