using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.PropertiesSystem;

namespace Launcher;

/// <summary>
/// Microsoft 365's documents, as File Explorer's Home and Start's Recommended list them: the ones you opened, and
/// the ones others edited or shared with you, in OneDrive, SharePoint or Loop, whether or not Office on this PC has
/// opened them. Home is a shell folder, so they're read as its items, each with its web address
/// (System.Home.WebUrl), where it is ("Amos's OneDrive") and what happened to it ("Amos edited this"). Its files on
/// this PC are left out: the file index has them already.
/// </summary>
internal static class ExplorerHome
{
    private const string Folder = "shell:::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}";

    private static readonly ShellThread Reader = new("Home", ThreadPriority.BelowNormal);

    /// <summary>The documents in the cloud that Home lists; none if it can't be read (Windows 10, or no Microsoft 365 account).</summary>
    public static Task<List<RecentDocument>> Read() => Reader.Run(() =>
    {
        try
        {
            return ReadDocuments();
        }
        catch (Exception e) when (e is COMException or ArgumentException or FileNotFoundException)
        {
            return [];
        }
    });

    private static List<RecentDocument> ReadDocuments()
    {
        var documents = new List<RecentDocument>();
        if (Key("System.Home.WebUrl") is not { } webUrl) return documents;
        // Its title, as Start shows it ("Kumasi Seating Arrangement"). System.FileName is escaped as in its address
        // ("Kumasi%20Seating…"), so it's not used.
        var title = Key("System.Home.FullName") ?? Key("System.ItemNameDisplayWithoutExtension");
        var where = Key("System.Home.ItemFolderPathDisplay") ?? Key("System.ItemFolderPathDisplay");
        var site = Key("System.Home.SiteUrl");
        var activity = Key("System.ActivityInfo");
        var isFolder = Key("System.IsFolder");
        var accessed = Key("System.DateAccessed");
        var modified = Key("System.DateModified");

        IShellItem? home = null;
        IEnumShellItems? items = null;
        try
        {
            PInvoke.SHCreateItemFromParsingName(Folder, null, out home).ThrowOnFailure();
            home.BindToHandler(null, in PInvoke.BHID_EnumItems, out items);
            var next = new IShellItem[1];
            while (items.Next(next, out var fetched).Succeeded && fetched == 1)
            {
                var item = next[0];
                try
                {
                    if (item is not IShellItem2 properties || IsOnThisPC(item)) continue;
                    if (Text(properties, webUrl) is not { } url || !OfficeRecent.IsWeb(url)) continue;
                    var name = Text(properties, title) ?? Text(properties, null);
                    if (string.IsNullOrEmpty(name)) continue;
                    var folder = Flag(properties, isFolder);
                    var opened = Later(Time(properties, accessed), Time(properties, modified));
                    documents.Add(new RecentDocument(name, url, folder, opened, Text(properties, where), Text(properties, activity),
                        Text(properties, site)));
                }
                catch (Exception e) when (e is COMException or ArgumentException)
                {
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
        }
        finally
        {
            if (items is not null) Marshal.ReleaseComObject(items);
            if (home is not null) Marshal.ReleaseComObject(home);
        }
        return documents;
    }

    /// <summary>A property's key, by its name; null where this Windows doesn't know it.</summary>
    private static PROPERTYKEY? Key(string name) =>
        PInvoke.PSGetPropertyKeyFromName(name, out var key).Succeeded ? key : null;

    /// <summary>A text property, or the item's name for a null key; null if it has none.</summary>
    private static string? Text(IShellItem2 item, PROPERTYKEY? key)
    {
        PWSTR value;
        if (key is { } k)
        {
            if (item.GetString(in k, out value).Failed) return null;
        }
        else
        {
            item.GetDisplayName(SIGDN.SIGDN_NORMALDISPLAY, out value);
        }
        var text = AppIndex.Take(value);
        return text.Length > 0 ? text : null;
    }

    /// <summary>
    /// Whether it's a file or folder on this PC, which the file index covers: it has a path. For one in the cloud, the
    /// shell refuses to give one (E_INVALIDARG, which .NET raises as an ArgumentException).
    /// </summary>
    private static bool IsOnThisPC(IShellItem item)
    {
        try
        {
            item.GetDisplayName(SIGDN.SIGDN_FILESYSPATH, out var path);
            return AppIndex.Take(path).Length > 0;
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return false;
        }
    }

    private static bool Flag(IShellItem2 item, PROPERTYKEY? key)
    {
        if (key is not { } k) return false;
        try
        {
            item.GetBool(in k, out var value);
            return value;
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return false;
        }
    }

    private static DateTime Time(IShellItem2 item, PROPERTYKEY? key)
    {
        if (key is not { } k) return DateTime.MinValue;
        try
        {
            item.GetFileTime(in k, out var time);
            var ticks = ((long)time.dwHighDateTime << 32) | time.dwLowDateTime;
            return ticks > 0 ? DateTime.FromFileTimeUtc(ticks) : DateTime.MinValue;
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return DateTime.MinValue;
        }
    }

    private static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;
}
