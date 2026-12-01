using System.Globalization;
using System.Text;

namespace Launcher;

/// <summary>Which side of an email a person is on: who it's from, or who it went to (Cc included).</summary>
public enum MailRole { From, To }

/// <summary>Only the emails from, or to, the person at <paramref name="Address"/> (<paramref name="Name"/>, as shown).</summary>
public sealed record MailFilter(MailRole Role, string Name, string Address);

/// <summary>
/// An email in Outlook: its subject, who sent it (<paramref name="From"/>, by name), when it came, the ID Outlook
/// opens it by (<paramref name="EntryId"/>), and the start of its text (<paramref name="Preview"/>, as Outlook's
/// list shows under the subject).
/// </summary>
public sealed record MailHit(string Subject, string From, DateTime Received, string EntryId, double Score, string Preview = "", string Conversation = "");

/// <summary>
/// Classic Outlook's mail, as Windows Search indexes it. Outlook keeps a copy of the mailbox on this PC and hands it
/// to the index, as Start searched it in Windows 7; so it's searched with no sign-in of the launcher's own, and with
/// nothing asked of Outlook until an email is opened. Its items are at mapi16:// addresses, which end in the email's
/// ID, written one byte to a character (see <see cref="EntryIdOf"/>). New Outlook gives the index nothing.
/// </summary>
public static partial class OutlookMail
{
    /// <summary>Mail is searched from this many characters typed: fewer start a word in nearly every email.</summary>
    public const int MinQueryLength = 3;

    /// <summary>Where the index keeps Outlook's items (Outlook 2016 and later, Microsoft 365 included).</summary>
    public const string Scope = "mapi16:";

    /// <summary>
    /// The ID Outlook opens an email by (its GetItemFromID), from the email's address in the index. The address's last
    /// part is the ID, each byte written as a character from U+AC00 (byte 0) to U+ACFF (byte 255). An attachment's
    /// address goes on past its email's ("…/at=…:offer.pdf") and has none. Null for an address that isn't an email's.
    /// </summary>
    public static string? EntryIdOf(string itemUrl)
    {
        if (!itemUrl.StartsWith("mapi16://", StringComparison.OrdinalIgnoreCase) || itemUrl.Contains("/at=", StringComparison.Ordinal))
            return null;
        var id = itemUrl.AsSpan(itemUrl.LastIndexOf('/') + 1);
        if (id.IsEmpty) return null;
        var hex = new StringBuilder(id.Length * 2);
        foreach (var c in id)
        {
            if (c is < '가' or > '곿') return null;
            hex.Append((c - 0xAC00).ToString("X2", CultureInfo.InvariantCulture));
        }
        return hex.ToString();
    }

    /// <summary>
    /// What was typed, as the index's full-text condition: every word, each found as the start of a word ("bon*"),
    /// as Outlook's own search finds them. Only letters and digits are kept, so nothing typed is read as the query's
    /// own syntax ("BP-26.2" is "BP", "26" and "2"). Null when there's too little to search for: fewer than
    /// <paramref name="minLength"/> characters, or no word.
    /// </summary>
    public static string? Condition(string query, int minLength = MinQueryLength)
    {
        if (query.Trim().Length < Math.Max(1, minLength)) return null;
        var words = Words(query);
        return words.Count == 0 ? null : string.Join(" AND ", words.Select(w => $"\"{w}*\""));
    }

    /// <summary>What was typed, as the words it's searched by: each run of letters and digits.</summary>
    public static List<string> Words(string query)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in query + " ")
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(c);
                continue;
            }
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }
        return words;
    }

    /// <summary>
    /// The index query for the <paramref name="top"/> newest emails matching <paramref name="condition"/> (see
    /// <see cref="Condition"/>), anywhere in them: subject, sender or body; every email if it's null. With
    /// <paramref name="filters"/>, only the emails from (or to) each one's person: from Abena and to Kofi. Attachments
    /// are left out; they're "document" items, not "email" ones.
    /// </summary>
    public static string Sql(string? condition, int top, IReadOnlyList<MailFilter>? filters = null) =>
        Select(Columns, top, condition, filters);

    /// <summary>What the people query (<see cref="PeopleSql"/>) reads of each email, in this order (see <see cref="PeopleColumn"/>).</summary>
    public static readonly string[] PeopleColumns =
    [
        "System.Message.FromName", "System.Message.FromAddress", "System.Message.ToName", "System.Message.ToAddress",
        "System.Message.CcName", "System.Message.CcAddress", "System.Message.DateReceived",
    ];

    /// <summary>Where each of <see cref="PeopleColumns"/> is in a row the people query returns.</summary>
    public enum PeopleColumn { FromName, FromAddress, ToName, ToAddress, CcName, CcAddress, Received }

    /// <summary>
    /// The index query for who sent and received the <paramref name="top"/> newest emails whose
    /// <paramref name="role"/>'s names or addresses match <paramref name="condition"/> (for "from:", the senders'; for
    /// "to:", the recipients', Cc included), or the newest of all if it's null: the people of <see cref="OutlookPeople"/>.
    /// Only those columns are searched, so a name found in an email's text doesn't crowd out the people who have it.
    /// Among the emails <paramref name="filters"/> already keep: after "From Abena", "to:" finds whom she wrote to.
    /// </summary>
    public static string PeopleSql(string? condition, MailRole role, int top, IReadOnlyList<MailFilter>? filters = null)
    {
        var columns = role == MailRole.From
            ? new[] { "System.Message.FromName", "System.Message.FromAddress" }
            : ["System.Message.ToName", "System.Message.ToAddress", "System.Message.CcName", "System.Message.CcAddress"];
        var where = condition is null ? null : "(" + string.Join(" OR ", columns.Select(c => $"CONTAINS({c}, '{condition}')")) + ")";
        return Select(PeopleColumns, top, null, filters, where);
    }

    private static string Select(string[] columns, int top, string? condition, IReadOnlyList<MailFilter>? filters, string? more = null)
    {
        var where = new StringBuilder($"SCOPE='{Scope}' AND System.Kind = 'email'");
        if (condition is not null) where.Append($" AND CONTAINS(*, '{condition}')");
        if (more is not null) where.Append($" AND {more}");
        foreach (var filter in filters ?? [])
        {
            // Quotes doubled, as SQL escapes them; an address can have one ("o'neil@…"). The index compares
            // addresses ignoring case, and a list (the recipients) by each of its values.
            var address = filter.Address.Replace("'", "''", StringComparison.Ordinal);
            where.Append(filter.Role == MailRole.From
                ? $" AND System.Message.FromAddress = '{address}'"
                : $" AND (System.Message.ToAddress = '{address}' OR System.Message.CcAddress = '{address}')");
        }
        return $"SELECT TOP {top} {string.Join(", ", columns)} FROM SystemIndex WHERE {where} ORDER BY System.Message.DateReceived DESC";
    }

    /// <summary>What the query reads of each email, in this order (see <see cref="Column"/>).</summary>
    public static readonly string[] Columns =
    [
        "System.Subject", "System.Message.FromName", "System.Message.DateReceived", "System.ItemUrl",
        "System.Search.AutoSummary", "System.Message.FromAddress", "System.Message.ToName", "System.IsFlagged",
        "System.Message.ConversationID",
    ];

    /// <summary>Where each of <see cref="Columns"/> is in a row the query returns.</summary>
    public enum Column { Subject, FromName, Received, Url, Summary, FromAddress, ToName, Flagged, Conversation }

    // On the same scale as files (see FileMatch). A subject is a sentence, not a name you'd type, so an email whose
    // subject or sender has every word ranks with a file found inside its name, below one whose name starts with
    // them; one the index found only by its body, as the loosest match. Between the two, by how many of the words
    // are in the subject or sender (a recipient counts half).
    private const double InHeader = Matcher.Substring;
    private const double InBody = Matcher.Fuzzy;
    private const double InRecipients = 0.5;

    /// <summary>The most an email's age takes from its score.</summary>
    private const double MaxAge = 50;

    /// <summary>
    /// How likely an email is to be the one you mean. What you type is most often a word of its subject or who it's
    /// from ("abena bonus": Abena's email about the bonus), in any mix, so each word counts where it's found: in the
    /// subject or the sender's name or address in full, in a recipient's name by half, only in the body not at all.
    /// Then the newer first, as Outlook lists what it finds; a flagged email is one you've kept to come back to, so
    /// it ranks as if it came today. How long a subject is, or where in it the words are, doesn't count.
    /// </summary>
    public static double Score(string query, string subject, string from, string to, DateTime received, bool flagged, DateTime now)
    {
        var words = Words(query);
        if (words.Count == 0) return InBody - Age(received, now);
        var header = Words(subject + " " + from);
        var recipients = Words(to);
        var found = words.Sum(w => header.Any(h => Starts(h, w)) ? 1 : recipients.Any(r => Starts(r, w)) ? InRecipients : 0);
        return InBody + (InHeader - InBody) * found / words.Count - (flagged ? 0 : Age(received, now));
    }

    private static bool Starts(string word, string typed) => word.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>
    /// What an email's age takes from its score: more the older it is, so no two ages tie, but never
    /// <see cref="MaxAge"/>, so an old email never falls below a newer one with fewer of the words where you'd look.
    /// Half of it at a month.
    /// </summary>
    private static double Age(DateTime received, DateTime now)
    {
        var days = Math.Max(0, (now - received).TotalDays);
        return MaxAge * days / (days + 30);
    }

    /// <summary>
    /// The best of each conversation, best first: a thread found ten times shows once, as its best match (most often
    /// its newest message), as Outlook's conversation view shows it. An email with no conversation is its own.
    /// </summary>
    public static List<MailHit> BestOfEachConversation(IEnumerable<MailHit> hits)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return hits.OrderByDescending(h => h.Score).ThenByDescending(h => h.Received)
            .Where(h => h.Conversation.Length == 0 || seen.Add(h.Conversation))
            .ToList();
    }

    /// <summary>
    /// A text property from the index as one line: some, like the sender's name, come as a list (one name per
    /// sender), and are joined ("Abena Mensah, Kofi Owusu"). Empty for none.
    /// </summary>
    public static string Text(object? value) => value switch
    {
        string text => text.Trim(),
        IEnumerable<string> list => string.Join(", ", list.Select(t => t.Trim()).Where(t => t.Length > 0)),
        _ => "",
    };

    /// <summary>
    /// The start of an email's text, as the index summarises it (System.Search.AutoSummary), on one line: its line
    /// breaks and runs of spaces, which lay out an email, are one space each.
    /// </summary>
    public static string Preview(object? summary)
    {
        var text = new StringBuilder();
        foreach (var part in Text(summary).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (text.Length > 0) text.Append(' ');
            text.Append(part);
            if (text.Length >= PreviewLength) break;
        }
        return text.Length > PreviewLength ? text.ToString(0, PreviewLength) : text.ToString();
    }

    /// <summary>More than a row's second line holds at its widest: the rest would be cut anyway.</summary>
    private const int PreviewLength = 200;

    /// <summary>
    /// When an email came, as you'd say it, saying no more than tells it apart: "Now", "12 minutes ago", the time
    /// today ("09:07"), "Yesterday", the day this week ("Wednesday"), the day this year ("12 November"), or the day
    /// before that ("12 November 2025"). Times and dates are written as this PC writes them (<paramref name="culture"/>).
    /// </summary>
    public static string When(DateTime received, DateTime now, CultureInfo culture)
    {
        var minutes = (int)(now - received).TotalMinutes;
        if (minutes < 1) return "Now";
        if (minutes < 60) return minutes == 1 ? "1 minute ago" : $"{minutes} minutes ago";
        var days = (now.Date - received.Date).TotalDays;
        if (days == 0) return received.ToString("t", culture);
        if (days == 1) return "Yesterday";
        if (days < 7) return received.ToString("dddd", culture);
        var format = culture.DateTimeFormat;
        if (received.Year == now.Year) return received.ToString(format.MonthDayPattern, culture);
        // The PC's long date, without the day of the week: "12 November 2025", "November 12, 2025".
        return received.ToString(Weekday().Replace(format.LongDatePattern, "").Trim(), culture);
    }

    /// <summary>The day of the week in a date pattern, with what separates it from the rest ("dddd, ").</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"d{4}[,\s]*|[,\s]*d{4}")]
    private static partial System.Text.RegularExpressions.Regex Weekday();
}
