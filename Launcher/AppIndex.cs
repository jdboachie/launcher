using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Launcher;

/// <summary>
/// Every app in the Start menu's All apps list, read from the shell's Applications folder
/// (shell:AppsFolder): desktop apps and Store apps alike, each with an id the shell can open.
/// </summary>
internal static class AppIndex
{
    /// <summary>The Applications folder's shell path: an app's id after it opens the app, as typed into Run.</summary>
    private const string AppsFolder = @"shell:AppsFolder\";

    private static readonly ShellThread Worker = new("App index");

    public static Task<List<AppEntry>> Load() => Worker.Run(Enumerate);

    /// <summary>Opens an app by its id, the way Start does.</summary>
    public static void Launch(string id)
    {
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        using var _ = Process.Start(new ProcessStartInfo(AppsFolder + id) { UseShellExecute = true });
    }

    public static string ShellPath(string id) => AppsFolder + id;

    private static List<AppEntry> Enumerate()
    {
        PInvoke.SHGetKnownFolderItem(in PInvoke.FOLDERID_AppsFolder, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, default, out IShellItem folder).ThrowOnFailure();
        IEnumShellItems? items = null;
        try
        {
            folder.BindToHandler(null, in PInvoke.BHID_EnumItems, out items);
            var apps = new List<AppEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var next = new IShellItem[1];
            while (items.Next(next, out var fetched).Succeeded && fetched == 1)
            {
                var item = next[0];
                try
                {
                    var name = DisplayName(item, SIGDN.SIGDN_NORMALDISPLAY);
                    var id = DisplayName(item, SIGDN.SIGDN_PARENTRELATIVEPARSING);
                    if (AppFilter.Keep(name, id) && seen.Add(id)) apps.Add(new AppEntry(id, name, Program: ProgramOf(item)));
                }
                catch (COMException)
                {
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
            return apps;
        }
        finally
        {
            if (items is not null) Marshal.ReleaseComObject(items);
            Marshal.ReleaseComObject(folder);
        }
    }

    private static string DisplayName(IShellItem item, SIGDN form)
    {
        item.GetDisplayName(form, out var name);
        return Take(name);
    }

    /// <summary>The .exe a desktop app's shortcut starts (System.Link.TargetParsingPath), which its windows are matched by.</summary>
    private static string? ProgramOf(IShellItem item)
    {
        if (item is not IShellItem2 item2 || item2.GetString(in PInvoke.PKEY_Link_TargetParsingPath, out var value).Failed) return null;
        var target = Take(value);
        return target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(target) ? target : null;
    }

    /// <summary>A string the shell allocated for the caller: copied, then freed.</summary>
    internal static unsafe string Take(PWSTR text)
    {
        try
        {
            return text.ToString();
        }
        finally
        {
            PInvoke.CoTaskMemFree(text.Value);
        }
    }
}
