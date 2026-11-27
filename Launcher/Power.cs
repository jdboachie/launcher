using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Launcher;

/// <summary>Start's account and power actions, through the documented Win32 calls.</summary>
internal static class Power
{
    private const uint EWX_LOGOFF = 0x0;
    private const uint SHUTDOWN_RESTART = 0x4;
    private const uint SHUTDOWN_POWEROFF = 0x8;
    private const uint SHUTDOWN_HYBRID = 0x200;
    private const uint SHTDN_REASON_MAJOR_OTHER = 0x0;
    private const uint SHTDN_REASON_FLAG_PLANNED = 0x80000000;
    private const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
    private const uint TOKEN_QUERY = 0x8;
    private const uint SE_PRIVILEGE_ENABLED = 0x2;

    public static void Lock() => Check(LockWorkStation());

    public static void SignOut() => Check(ExitWindowsEx(EWX_LOGOFF, SHTDN_REASON_MAJOR_OTHER | SHTDN_REASON_FLAG_PLANNED));

    /// <summary>Returns once the PC wakes up again.</summary>
    public static void Sleep() => Check(SetSuspendState(hibernate: false, force: false, disableWakeEvent: false));

    /// <summary>Shuts down the way Start does, with fast startup (a hybrid shutdown) where it's turned on.</summary>
    public static void ShutDown() => Shutdown(SHUTDOWN_POWEROFF | SHUTDOWN_HYBRID);

    public static void Restart() => Shutdown(SHUTDOWN_RESTART);

    private static void Shutdown(uint flags)
    {
        EnablePrivilege("SeShutdownPrivilege");
        var error = InitiateShutdown(null, null, 0, flags, SHTDN_REASON_MAJOR_OTHER | SHTDN_REASON_FLAG_PLANNED);
        if (error != 0) throw new Win32Exception((int)error);
    }

    /// <summary>Shutting down needs a privilege every user holds but that starts out disabled in the process's token.</summary>
    private static void EnablePrivilege(string name)
    {
        Check(OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token));
        try
        {
            Check(LookupPrivilegeValue(null, name, out var luid));
            var privileges = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = SE_PRIVILEGE_ENABLED };
            Check(AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero));
            var error = Marshal.GetLastWin32Error();
            if (error != 0) throw new Win32Exception(error);
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }

    private static void Check(bool succeeded)
    {
        if (!succeeded) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    // A LUID is two 32-bit halves, so it sits 4 bytes in, not 8: hence Pack = 4.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public long Luid;
        public uint Attributes;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ExitWindowsEx(uint flags, uint reason);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool force, bool disableWakeEvent);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint InitiateShutdown(string? machine, string? message, uint gracePeriod, uint flags, uint reason);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES state, uint length, IntPtr previous, IntPtr returnLength);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
}
