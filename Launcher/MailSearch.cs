using System.Data.OleDb;
using System.Runtime.InteropServices;
using Windows.Win32;

namespace Launcher;

/// <summary>
/// Searches classic Outlook's mail in Windows Search's index, and opens an email in Outlook (see
/// <see cref="OutlookMail"/>). The index is read on a thread of its own, one search at a time, over one connection
/// kept open; a search a newer keystroke has made pointless is skipped before it's asked.
/// </summary>
internal static class MailSearch
{
    /// <summary>After the index couldn't be reached (Windows Search turned off), how long before it's tried again.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private const string ConnectionString = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";

    private static readonly ShellThread Reader = new("Mail", ThreadPriority.BelowNormal);
    private static readonly ShellThread Opener = new("Outlook");
    private static OleDbConnection? _connection;
    private static DateTime _failedAt = DateTime.MinValue;

    /// <summary>
    /// Of the <paramref name="limit"/> newest emails matching <paramref name="query"/>, the best of each conversation,
    /// ranked best first (see <see cref="OutlookMail.Score"/>); none if fewer than <paramref name="minLength"/>
    /// characters are typed, or there's no index. With <paramref name="minLength"/> 0, nothing typed finds the newest
    /// emails. With <paramref name="filters"/>, only the emails from (or to) each one's person.
    /// </summary>
    public static Task<List<MailHit>> Search(string query, int limit, CancellationToken cancel,
        int minLength = OutlookMail.MinQueryLength, IReadOnlyList<MailFilter>? filters = null) => Reader.Run(() =>
    {
        var condition = OutlookMail.Condition(query, minLength);
        if (cancel.IsCancellationRequested || condition is null && (minLength > 0 || query.Trim().Length > 0)) return [];
        var now = DateTime.Now;
        var hits = new List<MailHit>();
        var read = Query(OutlookMail.Sql(condition, limit, filters), cancel, reader =>
        {
            object Read(OutlookMail.Column column) => reader[(int)column];
            if (Read(OutlookMail.Column.Url) is not string url || OutlookMail.EntryIdOf(url) is not { } id) return;
            var subject = OutlookMail.Text(Read(OutlookMail.Column.Subject));
            // Lists, one per sender or recipient.
            var from = OutlookMail.Text(Read(OutlookMail.Column.FromName));
            var fromAddress = OutlookMail.Text(Read(OutlookMail.Column.FromAddress));
            var to = OutlookMail.Text(Read(OutlookMail.Column.ToName));
            var received = Time(Read(OutlookMail.Column.Received));
            var flagged = Read(OutlookMail.Column.Flagged) is true;
            var score = OutlookMail.Score(query, subject, from + " " + fromAddress, to, received, flagged, now);
            hits.Add(new MailHit(subject.Length > 0 ? subject : "(No subject)", from, received, id, score,
                OutlookMail.Preview(Read(OutlookMail.Column.Summary)), OutlookMail.Text(Read(OutlookMail.Column.Conversation))));
        });
        return read ? OutlookMail.BestOfEachConversation(hits) : [];
    });

    /// <summary>How many of the newest matching emails the people in them are gathered from.</summary>
    private const int PeopleEmails = 300;

    /// <summary>The fewest characters the index is asked to find people by: one letter starts a word in nearly every
    /// email, and asking takes seconds, so for one the newest emails' people are filtered here instead.</summary>
    private const int PeopleQueryMinLength = 2;

    /// <summary>
    /// The people <paramref name="query"/> finds on the <paramref name="role"/> side of your emails (who sent them,
    /// or who they went to), among the newest emails with them that <paramref name="filters"/> keep, best first (see
    /// <see cref="OutlookPeople.Gather"/>; you, <paramref name="me"/>, only once your name's typed). With nothing
    /// typed, the people of the newest emails.
    /// </summary>
    public static Task<List<Person>> People(string query, MailRole role, IReadOnlyList<MailFilter> filters, string? me,
        CancellationToken cancel) => Reader.Run(() =>
    {
        var condition = OutlookMail.Condition(query, PeopleQueryMinLength);
        if (cancel.IsCancellationRequested || condition is null && OutlookMail.Words(query).Count == 0 && query.Trim().Length > 0) return [];
        var emails = new List<MailPeople>();
        var read = Query(OutlookMail.PeopleSql(condition, role, PeopleEmails, filters), cancel, reader =>
        {
            string[] Read(OutlookMail.PeopleColumn column) => List(reader[(int)column]);
            emails.Add(new MailPeople(Read(OutlookMail.PeopleColumn.FromName), Read(OutlookMail.PeopleColumn.FromAddress),
                [.. Read(OutlookMail.PeopleColumn.ToName), .. Read(OutlookMail.PeopleColumn.CcName)],
                [.. Read(OutlookMail.PeopleColumn.ToAddress), .. Read(OutlookMail.PeopleColumn.CcAddress)],
                Time(reader[(int)OutlookMail.PeopleColumn.Received])));
        });
        return read ? OutlookPeople.Gather(emails, query, me, role) : [];
    });

    /// <summary>
    /// Runs <paramref name="sql"/> on the index, giving each row to <paramref name="row"/>. False if it was cancelled.
    /// Throws <see cref="MailSearchUnavailableException"/> if the index couldn't be read (Windows Search turned off),
    /// after which it isn't asked again for a while, and throws the same meanwhile.
    /// </summary>
    private static bool Query(string sql, CancellationToken cancel, Action<OleDbDataReader> row)
    {
        if (DateTime.UtcNow - _failedAt < RetryAfter) throw new MailSearchUnavailableException();
        try
        {
            if (_connection is null)
            {
                _connection = new OleDbConnection(ConnectionString);
                _connection.Open();
            }
            using var command = new OleDbCommand(sql, _connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (cancel.IsCancellationRequested) return false;
                row(reader);
            }
            return true;
        }
        catch (Exception e) when (e is OleDbException or InvalidOperationException or COMException)
        {
            App.Log(e);
            _connection?.Dispose();
            _connection = null;
            _failedAt = DateTime.UtcNow;
            throw new MailSearchUnavailableException();
        }
    }

    /// <summary>A time from the index, which gives them in UTC, as this PC's.</summary>
    private static DateTime Time(object value) =>
        value is DateTime at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime() : DateTime.MinValue;

    /// <summary>A list property from the index (one value per sender or recipient); a lone value as a list of one.</summary>
    private static string[] List(object value) => value switch
    {
        string[] list => list,
        string one => [one],
        IEnumerable<object> items => [.. items.Select(i => i?.ToString() ?? "")],
        _ => [],
    };

    /// <summary>Classic Outlook's program, as it registers itself with Windows; null if it isn't installed. Its icon is the emails'.</summary>
    public static string? OutlookPath { get; } = ReadOutlookPath();

    private static string? ReadOutlookPath()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\OUTLOOK.EXE");
        return key?.GetValue(null) is string path && File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Opens an email in its own window, as double-clicking it in Outlook does. Outlook is asked through its
    /// automation (COM), which starts it if it isn't running.
    /// </summary>
    public static Task Open(string entryId) => Opener.Run(() =>
    {
        var type = Type.GetTypeFromProgID("Outlook.Application") ?? throw new InvalidOperationException("Classic Outlook isn't installed.");
        object? outlook = null, session = null, item = null;
        try
        {
            outlook = Activator.CreateInstance(type)!;
            session = ((dynamic)outlook).Session;
            item = ((dynamic)session).GetItemFromID(entryId);
            PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
            ((dynamic)item).Display();
        }
        finally
        {
            // Let go at once: Outlook, started for this, closes with the email's window rather than waiting on us.
            foreach (var o in new[] { item, session, outlook })
                if (o is not null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }
        return true;
    });
}

/// <summary>Outlook's mail couldn't be searched: Windows Search, which indexes it, didn't answer.</summary>
internal sealed class MailSearchUnavailableException() : Exception("Windows Search isn't answering, so mail can't be searched");
