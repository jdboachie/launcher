using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Shutdown;

namespace Launcher;

/// <summary>Start's account and power actions, through the documented Win32 calls.</summary>
internal static unsafe class Power
{
    private const SHUTDOWN_REASON Planned = SHUTDOWN_REASON.SHTDN_REASON_MAJOR_OTHER | SHUTDOWN_REASON.SHTDN_REASON_FLAG_PLANNED;

    public static void Lock() => Check(PInvoke.LockWorkStation());

    public static void SignOut() => Check(PInvoke.ExitWindowsEx(EXIT_WINDOWS_FLAGS.EWX_LOGOFF, Planned));

    /// <summary>
    /// Whether the PC can sleep. Not every PC can: with Hyper-V or memory integrity on, for one, firmware sleep (S3) is
    /// often off, and Start leaves Sleep out of its menu.
    /// </summary>
    public static bool CanSleep => PInvoke.IsPwrSuspendAllowed();

    /// <summary>Whether hibernation is turned on (powercfg /hibernate).</summary>
    public static bool CanHibernate => PInvoke.IsPwrHibernateAllowed();

    /// <summary>Returns once the PC wakes up again.</summary>
    public static void Sleep() => Check(PInvoke.SetSuspendState(bHibernate: false, bForce: false, bWakeupEventsDisabled: false));

    /// <summary>Returns once the PC is started again.</summary>
    public static void Hibernate() => Check(PInvoke.SetSuspendState(bHibernate: true, bForce: false, bWakeupEventsDisabled: false));

    /// <summary>Shuts down the way Start does, with fast startup (a hybrid shutdown) where it's turned on.</summary>
    public static void ShutDown() => Shutdown(SHUTDOWN_FLAGS.SHUTDOWN_POWEROFF | SHUTDOWN_FLAGS.SHUTDOWN_HYBRID);

    public static void Restart() => Shutdown(SHUTDOWN_FLAGS.SHUTDOWN_RESTART);

    private static void Shutdown(SHUTDOWN_FLAGS flags)
    {
        EnablePrivilege(PInvoke.SE_SHUTDOWN_NAME);
        var error = PInvoke.InitiateShutdown(default, default, 0, flags, Planned);
        if (error != 0) throw new Win32Exception((int)error);
    }

    /// <summary>Shutting down needs a privilege every user holds but that starts out disabled in the process's token.</summary>
    private static void EnablePrivilege(string name)
    {
        Check(PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, out var token));
        try
        {
            Check(PInvoke.LookupPrivilegeValue(null, name, out var luid));
            var privileges = new TOKEN_PRIVILEGES { PrivilegeCount = 1 };
            privileges.Privileges[0] = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED };
            Check(PInvoke.AdjustTokenPrivileges(token, false, &privileges, 0, null, null));
            // It succeeds without enabling anything when the token lacks the privilege, and says so only here.
            var error = Marshal.GetLastPInvokeError();
            if (error != 0) throw new Win32Exception(error);
        }
        finally
        {
            PInvoke.CloseHandle(token);
        }
    }

    private static void Check(BOOL succeeded)
    {
        if (!succeeded) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private static void Check(BOOLEAN succeeded)
    {
        if (!succeeded) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }
}
