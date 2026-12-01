using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace Launcher;

/// <summary>
/// Settings and Control Panel, for search: Settings' pages and the settings on them (<see cref="SettingsCatalog"/>),
/// and Control Panel's items and tasks, read from the shell as Start reads them.
/// </summary>
internal static class WindowsSettings
{
    /// <summary>
    /// Windows' Settings search data. There are a few of these files, one per kind of device; this is the one the
    /// Settings app's data model (SystemSettings.DataModel.dll) names.
    /// </summary>
    private static readonly string SearchData = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        "ImmersiveControlPanel", "Settings", "AllSystemSettings_{FDB289F3-FCFC-4702-8015-18926E996EC1}.xml");

    /// <summary>
    /// Control Panel's items (Mouse, Sound, Device Manager…) and its tasks ("Change how your mouse works"), as
    /// shell folders: All Control Panel Items, and All Tasks. The shell lists only what applies to this PC, named in
    /// the user's language.
    /// </summary>
    private static readonly string[] ControlPanelFolders =
    [
        "shell:::{21EC2020-3AEA-1069-A2DD-08002B30309D}",
        "shell:::{ED7BA470-8E54-465E-825C-99712043E01C}",
    ];

    private const string ControlPanel = "Control Panel";

    private static readonly ShellThread Worker = new("Settings index", ThreadPriority.BelowNormal);

    /// <summary>
    /// Each Control Panel item's place in the shell's namespace (its ID list), by its id, from when it was listed.
    /// That's what opens it: the paths the shell gives Control Panel's tasks can't be parsed back into items.
    /// </summary>
    private static volatile Dictionary<string, byte[]> _controlPanelItems = new(StringComparer.OrdinalIgnoreCase);

    public static Task<List<SettingEntry>> Load(string cachePath) => Worker.Run(() =>
    {
        var entries = SettingsCatalog.Build(SettingsPages.All, ReadSearchData(cachePath));
        entries.AddRange(ReadControlPanel());
        return entries;
    });

    /// <summary>Windows' search data, from the copy on disk if it's current, else read and named afresh (and saved).</summary>
    private static List<WindowsSetting> ReadSearchData(string cachePath)
    {
        try
        {
            var info = new FileInfo(SearchData);
            if (!info.Exists) return [];
            var stamp = info.LastWriteTimeUtc.Ticks ^ info.Length;
            var language = CultureInfo.CurrentUICulture.Name;
            if (SettingsCatalogFile.Load(cachePath, SearchData, stamp, language) is { } saved) return saved;

            var settings = SettingsCatalog.ParseSearchData(File.ReadAllText(SearchData), Resolve);
            SettingsCatalogFile.Save(cachePath, SearchData, stamp, language, settings);
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            return [];
        }
    }

    /// <summary>A resource reference ("@{windows?ms-resource://…}", "@shell32.dll,-24405") read in the user's language.</summary>
    private static unsafe string? Resolve(string reference)
    {
        const int Capacity = 1024;
        var buffer = stackalloc char[Capacity];
        fixed (char* source = reference)
            return PInvoke.SHLoadIndirectString(source, buffer, Capacity, null).Succeeded ? new string(buffer) : null;
    }

    /// <summary>
    /// Control Panel's items and tasks, each with its ID list kept to open it by, and its icon read into the cache
    /// (unless it's there and recent) while the item is in hand, since some can't be found again by their path.
    /// </summary>
    private static List<SettingEntry> ReadControlPanel()
    {
        var entries = new List<SettingEntry>();
        var places = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var folderPath in ControlPanelFolders)
        {
            IShellItem? folder = null;
            IEnumShellItems? items = null;
            try
            {
                PInvoke.SHCreateItemFromParsingName(folderPath, null, out folder).ThrowOnFailure();
                folder.BindToHandler(null, in PInvoke.BHID_EnumItems, out items);
                var next = new IShellItem[1];
                while (items.Next(next, out var fetched).Succeeded && fetched == 1)
                {
                    var item = next[0];
                    try
                    {
                        var name = Name(item, SIGDN.SIGDN_NORMALDISPLAY);
                        var path = Name(item, SIGDN.SIGDN_DESKTOPABSOLUTEPARSING);
                        if (name.Length == 0 || places.ContainsKey(path)) continue;
                        places[path] = IdList(item);
                        entries.Add(new SettingEntry(path, name, path, ControlPanel, SettingKind.ControlPanel, []));
                        var icon = AppIcons.CacheFile(path);
                        if (!ShellIcons.IsCacheFresh(icon) && ShellIcons.Read(item) is { } pixels) ShellIcons.WriteCache(icon, pixels);
                    }
                    catch (COMException)
                    {
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(item);
                    }
                }
            }
            catch (Exception e) when (e is COMException or ArgumentException)
            {
                App.Log(e);
            }
            finally
            {
                if (items is not null) Marshal.ReleaseComObject(items);
                if (folder is not null) Marshal.ReleaseComObject(folder);
            }
        }
        _controlPanelItems = places;
        return entries;
    }

    /// <summary>A shell item's absolute ID list, copied out (it's a self-contained run of bytes).</summary>
    private static unsafe byte[] IdList(IShellItem item)
    {
        PInvoke.SHGetIDListFromObject(item, out var list).ThrowOnFailure();
        try
        {
            return new ReadOnlySpan<byte>(list, (int)PInvoke.ILGetSize(list)).ToArray();
        }
        finally
        {
            PInvoke.ILFree(list);
        }
    }

    private static string Name(IShellItem item, SIGDN form)
    {
        item.GetDisplayName(form, out var name);
        return AppIndex.Take(name);
    }

    /// <summary>
    /// Opens a page in Settings by its address, or a Control Panel item or task the way the shell does when it's
    /// double-clicked (its default verb), by the ID list it was listed with.
    /// </summary>
    public static unsafe void Open(SettingEntry entry)
    {
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        if (entry.Kind != SettingKind.ControlPanel)
        {
            using var _ = Process.Start(new ProcessStartInfo(entry.Target) { UseShellExecute = true });
            return;
        }

        if (!_controlPanelItems.TryGetValue(entry.Id, out var list)) return;
        fixed (byte* item = list)
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = PInvoke.SEE_MASK_INVOKEIDLIST,
                lpIDList = item,
                nShow = (int)Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWNORMAL,
            };
            if (!PInvoke.ShellExecuteEx(ref info)) throw new COMException("Couldn't open " + entry.Name, Marshal.GetHRForLastWin32Error());
        }
    }
}
