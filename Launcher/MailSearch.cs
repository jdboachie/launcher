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
    /// ranked best first (see <see cref="OutlookMail.Score"/>); none if there's too little typed, or no index.
    /// </summary>
    public static Task<List<MailHit>> Search(string query, int limit, CancellationToken cancel) => Reader.Run(() =>
    {
        if (cancel.IsCancellationRequested || OutlookMail.Condition(query) is not { } condition) return [];
        if (DateTime.UtcNow - _failedAt < RetryAfter) return [];
        var now = DateTime.Now;
        var hits = new List<MailHit>();
        try
        {
            if (_connection is null)
            {
                _connection = new OleDbConnection(ConnectionString);
                _connection.Open();
            }
            using var command = new OleDbCommand(OutlookMail.Sql(condition, limit), _connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (cancel.IsCancellationRequested) return [];
                object Read(OutlookMail.Column column) => reader[(int)column];
                if (Read(OutlookMail.Column.Url) is not string url || OutlookMail.EntryIdOf(url) is not { } id) continue;
                var subject = OutlookMail.Text(Read(OutlookMail.Column.Subject));
                // Lists, one per sender or recipient.
                var from = OutlookMail.Text(Read(OutlookMail.Column.FromName));
                var fromAddress = OutlookMail.Text(Read(OutlookMail.Column.FromAddress));
                var to = OutlookMail.Text(Read(OutlookMail.Column.ToName));
                // The index gives times in UTC.
                var received = Read(OutlookMail.Column.Received) is DateTime at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime() : DateTime.MinValue;
                var flagged = Read(OutlookMail.Column.Flagged) is true;
                var score = OutlookMail.Score(query, subject, from + " " + fromAddress, to, received, flagged, now);
                hits.Add(new MailHit(subject.Length > 0 ? subject : "(No subject)", from, received, id, score,
                    OutlookMail.Preview(Read(OutlookMail.Column.Summary)), OutlookMail.Text(Read(OutlookMail.Column.Conversation))));
            }
        }
        catch (Exception e) when (e is OleDbException or InvalidOperationException or COMException)
        {
            App.Log(e);
            _connection?.Dispose();
            _connection = null;
            _failedAt = DateTime.UtcNow;
            return [];
        }
        return OutlookMail.BestOfEachConversation(hits);
    });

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
