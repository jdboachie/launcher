using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Launcher;

/// <summary>
/// Every app in the Start menu's All apps list, read from the shell's Applications folder
/// (shell:AppsFolder): desktop apps and Store apps alike, each with an id the shell can open.
/// </summary>
internal static class AppIndex
{
    private const string AppsFolder = @"shell:AppsFolder\";
    private const uint SIGDN_NORMALDISPLAY = 0;
    private const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;

    private static readonly Guid FolderIdAppsFolder = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    private static readonly Guid BhidEnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");
    private static readonly ShellThread Worker = new("App index");

    public static Task<List<AppEntry>> Load() => Worker.Run(Enumerate);

    /// <summary>Opens an app by its id, the way Start does.</summary>
    public static void Launch(string id)
    {
        Native.AllowSetForegroundWindow(Native.ASFW_ANY);
        using var _ = Process.Start(new ProcessStartInfo(AppsFolder + id) { UseShellExecute = true });
    }

    public static string ShellPath(string id) => AppsFolder + id;

    private static List<AppEntry> Enumerate()
    {
        var folderId = FolderIdAppsFolder;
        var itemIid = typeof(IShellItem).GUID;
        SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref itemIid, out var folder);
        IEnumShellItems? items = null;
        try
        {
            var bhid = BhidEnumItems;
            var enumIid = typeof(IEnumShellItems).GUID;
            folder.BindToHandler(IntPtr.Zero, ref bhid, ref enumIid, out var pointer);
            items = (IEnumShellItems)Marshal.GetObjectForIUnknown(pointer);
            Marshal.Release(pointer);

            var apps = new List<AppEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
            {
                try
                {
                    item.GetDisplayName(SIGDN_NORMALDISPLAY, out var name);
                    item.GetDisplayName(SIGDN_PARENTRELATIVEPARSING, out var id);
                    if (AppFilter.Keep(name, id) && seen.Add(id)) apps.Add(new AppEntry(id, name));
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

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid riid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint count, out IShellItem item, out uint fetched);
        void Skip(uint count);
        void Reset();
        void Clone(out IEnumShellItems copy);
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetKnownFolderItem(ref Guid folderId, uint flags, IntPtr token, ref Guid riid, out IShellItem item);
}
