using System.Runtime.InteropServices;

namespace Launcher;

/// <summary>What's running: each app with windows open, and which app each of those windows belongs to.</summary>
internal sealed class RunningSnapshot(Dictionary<string, IntPtr> apps, Dictionary<IntPtr, string> windows)
{
    public static readonly RunningSnapshot None = new([], []);

    /// <summary>Each running app's id, with the window to switch to: its frontmost, preferring this virtual desktop.</summary>
    public IReadOnlyDictionary<string, IntPtr> Apps { get; } = apps;

    public bool Has(IntPtr window) => windows.ContainsKey(window);
}

/// <summary>
/// Keeps track of the apps with windows open, found the way the taskbar finds its buttons: visible top-level
/// windows that aren't tool windows or owned by another window, also counting those on other virtual desktops.
/// It looks again on its own thread whenever a window shows, closes, hides, changes desktop or comes to the front,
/// so the answer is ready before the launcher opens and it never has to look while opening.
/// </summary>
internal sealed class RunningApps : IDisposable
{
    private const uint GA_PARENT = 1;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const long WS_EX_APPWINDOW = 0x40000;
    private const uint GW_OWNER = 4;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int SW_RESTORE = 9;
    private const string ExplorerId = "Microsoft.Windows.Explorer";

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_OBJECT_DESTROY = 0x8001;
    private const uint EVENT_OBJECT_HIDE = 0x8003;
    private const uint EVENT_OBJECT_CLOAKED = 0x8017;
    private const uint EVENT_OBJECT_UNCLOAKED = 0x8018;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const int OBJID_WINDOW = 0;
    private const uint WM_TIMER = 0x0113;
    private const uint WM_APP_LOOK = 0x8000 + 1;

    /// <summary>A burst of changes (an app starting shows several windows) gets one look, this long after the first.</summary>
    private const uint SettleMs = 50;

    private static readonly PROPERTYKEY AppUserModelId = new(new Guid("9f4c2855-9f79-4b39-a8d0-e1d42de1d5f3"), 5);

    private readonly Action<RunningSnapshot> _changed;
    private readonly WinEventProc _onEvent;
    private readonly Thread _thread;
    private volatile AppWindowMatcher _matcher = new([]);
    private RunningSnapshot _snapshot = RunningSnapshot.None;
    private uint _threadId;
    private UIntPtr _timer;

    /// <summary><paramref name="changed"/> is called on the watching thread with each new snapshot.</summary>
    public RunningApps(Action<RunningSnapshot> changed)
    {
        _changed = changed;
        _onEvent = OnEvent;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Running apps" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    /// <summary>The apps to match windows to have changed; looks again with them.</summary>
    public void SetApps(AppWindowMatcher matcher)
    {
        _matcher = matcher;
        Native.PostThreadMessage(_threadId, WM_APP_LOOK, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Brings a window to the front, restoring it if minimized. Switches virtual desktop if it's on another.</summary>
    public static bool SwitchTo(IntPtr hwnd)
    {
        if (!Native.IsWindow(hwnd)) return false;
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        return Native.SetForegroundWindow(hwnd);
    }

    public void Dispose() => Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = Native.GetCurrentThreadId();
        Native.PeekMessage(out _, IntPtr.Zero, 0, 0, Native.PM_NOREMOVE);
        // Out of context, the events arrive through this thread's message loop; this process's own windows are left out.
        const uint flags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
        var hooks = new[]
        {
            SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _onEvent, 0, 0, flags),
            SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE, IntPtr.Zero, _onEvent, 0, 0, flags),
            SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, IntPtr.Zero, _onEvent, 0, 0, flags),
        };
        ready.Set();

        try
        {
            while (Native.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                var due = message.message == WM_TIMER && _timer != UIntPtr.Zero && (nuint)message.wParam == (nuint)_timer;
                if (message.message == WM_APP_LOOK || due)
                {
                    if (_timer != UIntPtr.Zero) KillTimer(IntPtr.Zero, _timer);
                    _timer = UIntPtr.Zero;
                    Look();
                }
                else
                {
                    Native.DispatchMessage(ref message);
                }
            }
        }
        finally
        {
            foreach (var hook in hooks) UnhookWinEvent(hook);
        }
    }

    private void OnEvent(IntPtr hook, uint type, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (objectId != OBJID_WINDOW || childId != 0 || hwnd == IntPtr.Zero || _timer != UIntPtr.Zero) return;
        // Top-level windows only, or ones already counted (a destroyed window is no longer top-level, or anything).
        if (!_snapshot.Has(hwnd) && GetAncestor(hwnd, GA_PARENT) != GetDesktopWindow()) return;
        _timer = SetTimer(IntPtr.Zero, UIntPtr.Zero, SettleMs, IntPtr.Zero);
    }

    private void Look()
    {
        try
        {
            _snapshot = Find(_matcher);
            _changed(_snapshot);
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    }

    private static RunningSnapshot Find(AppWindowMatcher matcher)
    {
        var apps = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        var elsewhere = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        var windows = new Dictionary<IntPtr, string>();
        var processes = new Dictionary<uint, (string? AppId, string? Program)>();

        // Top-level windows come front to back, so the first of an app's windows is the one used last.
        EnumWindows((hwnd, _) =>
        {
            if (!HasTaskbarButton(hwnd, out var onThisDesktop)) return true;
            GetWindowThreadProcessId(hwnd, out var processId);
            if (!processes.TryGetValue(processId, out var process)) processes[processId] = process = ProcessInfo(processId);

            var id = matcher.Match(WindowAppId(hwnd) ?? process.AppId, process.Program);
            if (id is null) return true;
            windows[hwnd] = id;
            (onThisDesktop ? apps : elsewhere).TryAdd(id, hwnd);
            return true;
        }, IntPtr.Zero);

        foreach (var (id, hwnd) in elsewhere) apps.TryAdd(id, hwnd);
        return new RunningSnapshot(apps, windows);
    }

    private static bool HasTaskbarButton(IntPtr hwnd, out bool onThisDesktop)
    {
        onThisDesktop = true;
        if (!IsWindowVisible(hwnd)) return false;
        var style = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        var owned = GetWindow(hwnd, GW_OWNER) != IntPtr.Zero;
        if ((style & WS_EX_APPWINDOW) == 0 && (owned || (style & WS_EX_TOOLWINDOW) != 0)) return false;

        // The shell cloaks windows on other virtual desktops, and some it keeps hidden; only the first are open.
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out var cloaked, sizeof(int)) != 0 || cloaked == 0) return true;
        onThisDesktop = false;
        return VirtualDesktops.IsOnAnotherDesktop(hwnd);
    }

    /// <summary>The app id the window was given (System.AppUserModel.ID), if any; File Explorer's windows are Explorer.</summary>
    private static string? WindowAppId(IntPtr hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) == 0)
        {
            try
            {
                if (store.GetValue(AppUserModelId, out var value) == 0)
                {
                    var id = value.vt == VT_LPWSTR ? Marshal.PtrToStringUni(value.pointer) : null;
                    PropVariantClear(ref value);
                    if (!string.IsNullOrEmpty(id)) return id;
                }
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }

        // Explorer windows carry no id, and explorer.exe is no app's program; the taskbar files them under File Explorer.
        Span<char> name = stackalloc char[32];
        var length = GetClassName(hwnd, ref MemoryMarshal.GetReference(name), name.Length);
        return name[..length].SequenceEqual("CabinetWClass") ? ExplorerId : null;
    }

    /// <summary>A packaged process's app id (Store apps and the like), and the .exe it runs.</summary>
    private static (string? AppId, string? Program) ProcessInfo(uint processId)
    {
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero) return (null, null);
        try
        {
            Span<char> buffer = stackalloc char[1024];
            var length = buffer.Length;
            string? appId = GetApplicationUserModelId(process, ref length, ref MemoryMarshal.GetReference(buffer)) == 0
                ? new string(buffer[..Math.Max(0, length - 1)])
                : null;
            length = buffer.Length;
            string? program = QueryFullProcessImageName(process, 0, ref MemoryMarshal.GetReference(buffer), ref length)
                ? new string(buffer[..length])
                : null;
            return (appId, program);
        }
        finally
        {
            Native.CloseHandle(process);
        }
    }

    private const ushort VT_LPWSTR = 31;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PROPERTYKEY(Guid FormatId, uint PropertyId);

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPVARIANT
    {
        public ushort vt;
        private ushort reserved1, reserved2, reserved3;
        public IntPtr pointer;
        private IntPtr rest;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetAt(uint index, out PROPERTYKEY key);

        [PreserveSig]
        int GetValue(in PROPERTYKEY key, out PROPVARIANT value);
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    private delegate void WinEventProc(IntPtr hook, uint type, IntPtr hwnd, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc callback, uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr id, uint elapse, IntPtr callback);

    [DllImport("user32.dll")]
    private static extern bool KillTimer(IntPtr hwnd, UIntPtr id);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, ref char name, int capacity);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, out IPropertyStore store);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT value);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, ref char name, ref int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref int length, ref char appId);
}
