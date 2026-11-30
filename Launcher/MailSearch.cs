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
    /// The <paramref name="limit"/> newest emails matching <paramref name="query"/>, ranked best first (see
    /// <see cref="OutlookMail.Score"/>); none if there's too little typed, or no index.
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
                if (reader[3] is not string url || OutlookMail.EntryIdOf(url) is not { } id) continue;
                var subject = OutlookMail.Text(reader[0]);
                // A list, one name per sender.
                var from = OutlookMail.Text(reader[1]);
                // The index gives times in UTC.
                var received = reader[2] is DateTime at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime() : DateTime.MinValue;
                hits.Add(new MailHit(subject.Length > 0 ? subject : "(No subject)", from, received, id,
                    OutlookMail.Score(query, subject, from, received, now), OutlookMail.Preview(reader[4])));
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
        return hits.OrderByDescending(h => h.Score).ToList();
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
