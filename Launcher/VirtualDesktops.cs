using System.Runtime.InteropServices;

namespace Launcher;

/// <summary>
/// Windows' documented IVirtualDesktopManager. A window stays on the virtual desktop it was shown on, and the
/// shell cloaks it on every other one, so before revealing the launcher it's brought to the desktop you're on.
/// </summary>
internal static class VirtualDesktops
{
    private static readonly IVirtualDesktopManager? Manager = Create();

    /// <summary>
    /// Puts <paramref name="window"/> on the desktop <paramref name="current"/> (a window the user is looking at) is on.
    /// False if that couldn't be done, such as when <paramref name="current"/> is the taskbar or the desktop.
    /// </summary>
    public static bool BringTo(IntPtr window, IntPtr current)
    {
        if (Manager is null) return true;
        if (Manager.IsWindowOnCurrentVirtualDesktop(window, out var onCurrent) != 0 || onCurrent) return true;
        if (current == IntPtr.Zero || Manager.GetWindowDesktopId(current, out var desktop) != 0 || desktop == Guid.Empty) return false;
        return Manager.MoveWindowToDesktop(window, ref desktop) == 0;
    }

    /// <summary>
    /// Whether <paramref name="window"/> belongs to a virtual desktop other than this one (which is why the shell
    /// cloaks it). Hidden system windows the shell keeps cloaked belong to no desktop, so they're false.
    /// </summary>
    public static bool IsOnAnotherDesktop(IntPtr window) =>
        Manager is not null &&
        Manager.GetWindowDesktopId(window, out var desktop) == 0 && desktop != Guid.Empty &&
        Manager.IsWindowOnCurrentVirtualDesktop(window, out var onCurrent) == 0 && !onCurrent;

    private static IVirtualDesktopManager? Create()
    {
        try
        {
            return (IVirtualDesktopManager)new VirtualDesktopManagerClass();
        }
        catch (COMException)
        {
            return null;
        }
    }

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig]
        int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);

        [PreserveSig]
        int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

        [PreserveSig]
        int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }

    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
    private class VirtualDesktopManagerClass
    {
    }
}
