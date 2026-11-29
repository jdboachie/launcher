using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Launcher;

/// <summary>
/// Windows' documented IVirtualDesktopManager. A window stays on the virtual desktop it was shown on, and the
/// shell cloaks it on every other one, so before revealing the launcher it's brought to the desktop you're on.
/// </summary>
internal static unsafe class VirtualDesktops
{
    private static readonly IVirtualDesktopManager? Manager = Create();

    /// <summary>
    /// Puts <paramref name="window"/> on the desktop <paramref name="current"/> (a window the user is looking at) is on.
    /// False if that couldn't be done, such as when <paramref name="current"/> is the taskbar or the desktop.
    /// </summary>
    public static bool BringTo(HWND window, HWND current)
    {
        if (Manager is null) return true;
        BOOL onCurrent;
        if (Manager.IsWindowOnCurrentVirtualDesktop(window, &onCurrent).Failed || onCurrent) return true;
        Guid desktop;
        if (current.IsNull || Manager.GetWindowDesktopId(current, &desktop).Failed || desktop == Guid.Empty) return false;
        return Manager.MoveWindowToDesktop(window, &desktop).Succeeded;
    }

    /// <summary>
    /// Whether <paramref name="window"/> belongs to a virtual desktop other than this one (which is why the shell
    /// cloaks it). Hidden system windows the shell keeps cloaked belong to no desktop, so they're false.
    /// </summary>
    public static bool IsOnAnotherDesktop(HWND window)
    {
        if (Manager is null) return false;
        Guid desktop;
        BOOL onCurrent;
        return Manager.GetWindowDesktopId(window, &desktop).Succeeded && desktop != Guid.Empty &&
               Manager.IsWindowOnCurrentVirtualDesktop(window, &onCurrent).Succeeded && !onCurrent;
    }

    private static IVirtualDesktopManager? Create()
    {
        try
        {
            return (IVirtualDesktopManager)new VirtualDesktopManager();
        }
        catch (COMException)
        {
            return null;
        }
    }
}
