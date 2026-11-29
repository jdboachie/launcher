using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.System.Threading;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.Shell.PropertiesSystem;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Launcher;

/// <summary>What's running: each app with windows open, and which app each of those windows belongs to.</summary>
internal sealed class RunningSnapshot(Dictionary<string, HWND> apps, Dictionary<HWND, string> windows)
{
    public static readonly RunningSnapshot None = new([], []);

    /// <summary>Each running app's id, with the window to switch to: its frontmost, preferring this virtual desktop.</summary>
    public IReadOnlyDictionary<string, HWND> Apps { get; } = apps;

    public bool Has(HWND window) => windows.ContainsKey(window);
}

/// <summary>
/// Keeps track of the apps with windows open, found the way the taskbar finds its buttons: visible top-level
/// windows that aren't tool windows or owned by another window, also counting those on other virtual desktops.
/// It looks again on its own thread whenever a window shows, closes, hides, changes desktop or comes to the front,
/// so the answer is ready before the launcher opens and it never has to look while opening.
/// </summary>
internal sealed unsafe class RunningApps : IDisposable
{
    /// <summary>The app id File Explorer's windows are filed under, as on the taskbar.</summary>
    private const string ExplorerId = "Microsoft.Windows.Explorer";

    /// <summary>This thread's own message: the apps to match windows to have changed, so look again.</summary>
    private const uint WM_APP_LOOK = PInvoke.WM_APP + 1;

    /// <summary>A burst of changes (an app starting shows several windows) gets one look, this long after the first.</summary>
    private const uint SettleMs = 50;

    private readonly Action<RunningSnapshot> _changed;
    private readonly WINEVENTPROC _onEvent; // Kept in a field: Windows calls it for as long as the hooks last.
    private readonly Thread _thread;
    private volatile AppWindowMatcher _matcher = new([]);
    private RunningSnapshot _snapshot = RunningSnapshot.None;
    private uint _threadId;
    private nuint _timer;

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
        PInvoke.PostThreadMessage(_threadId, WM_APP_LOOK, default, default);
    }

    /// <summary>Brings a window to the front, restoring it if minimized. Switches virtual desktop if it's on another.</summary>
    public static bool SwitchTo(HWND hwnd)
    {
        if (!PInvoke.IsWindow(hwnd)) return false;
        if (PInvoke.IsIconic(hwnd)) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
        return PInvoke.SetForegroundWindow(hwnd);
    }

    public void Dispose() => PInvoke.PostThreadMessage(_threadId, PInvoke.WM_QUIT, default, default);

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = PInvoke.GetCurrentThreadId();
        PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        // Out of context, the events arrive through this thread's message loop; this process's own windows are left out.
        const uint flags = PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS;
        var hooks = new[]
        {
            PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, default, _onEvent, 0, 0, flags),
            PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_DESTROY, PInvoke.EVENT_OBJECT_HIDE, default, _onEvent, 0, 0, flags),
            PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_CLOAKED, PInvoke.EVENT_OBJECT_UNCLOAKED, default, _onEvent, 0, 0, flags),
        };
        ready.Set();

        try
        {
            while (PInvoke.GetMessage(out var message, HWND.Null, 0, 0) > 0)
            {
                var due = message.message == PInvoke.WM_TIMER && _timer != 0 && message.wParam.Value == _timer;
                if (message.message == WM_APP_LOOK || due)
                {
                    if (_timer != 0) PInvoke.KillTimer(HWND.Null, _timer);
                    _timer = 0;
                    Look();
                }
                else
                {
                    PInvoke.DispatchMessage(in message);
                }
            }
        }
        finally
        {
            foreach (var hook in hooks) PInvoke.UnhookWinEvent(hook);
        }
    }

    private void OnEvent(HWINEVENTHOOK hook, uint type, HWND hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (objectId != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || childId != 0 || hwnd.IsNull || _timer != 0) return;
        // Top-level windows only, or ones already counted (a destroyed window is no longer top-level, or anything).
        if (!_snapshot.Has(hwnd) && PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_PARENT) != PInvoke.GetDesktopWindow()) return;
        _timer = PInvoke.SetTimer(HWND.Null, 0, SettleMs, null);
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
        var apps = new Dictionary<string, HWND>(StringComparer.OrdinalIgnoreCase);
        var elsewhere = new Dictionary<string, HWND>(StringComparer.OrdinalIgnoreCase);
        var windows = new Dictionary<HWND, string>();
        var processes = new Dictionary<uint, (string? AppId, string? Program)>();

        // Top-level windows come front to back, so the first of an app's windows is the one used last.
        PInvoke.EnumWindows((hwnd, _) =>
        {
            if (!HasTaskbarButton(hwnd, out var onThisDesktop)) return true;
            PInvoke.GetWindowThreadProcessId(hwnd, out var processId);
            if (!processes.TryGetValue(processId, out var process)) processes[processId] = process = ProcessInfo(processId);

            var id = matcher.Match(WindowAppId(hwnd) ?? process.AppId, process.Program);
            if (id is null) return true;
            windows[hwnd] = id;
            (onThisDesktop ? apps : elsewhere).TryAdd(id, hwnd);
            return true;
        }, default);

        foreach (var (id, hwnd) in elsewhere) apps.TryAdd(id, hwnd);
        return new RunningSnapshot(apps, windows);
    }

    private static bool HasTaskbarButton(HWND hwnd, out bool onThisDesktop)
    {
        onThisDesktop = true;
        if (!PInvoke.IsWindowVisible(hwnd)) return false;
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        var owned = !PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER).IsNull;
        if (!style.HasFlag(WINDOW_EX_STYLE.WS_EX_APPWINDOW) && (owned || style.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW))) return false;

        // The shell cloaks windows on other virtual desktops, and some it keeps hidden; only the first are open.
        int cloaked;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(int)).Failed || cloaked == 0) return true;
        onThisDesktop = false;
        return VirtualDesktops.IsOnAnotherDesktop(hwnd);
    }

    /// <summary>The app id the window was given (System.AppUserModel.ID), if any; File Explorer's windows are Explorer.</summary>
    private static string? WindowAppId(HWND hwnd)
    {
        if (PInvoke.SHGetPropertyStoreForWindow(hwnd, out IPropertyStore store).Succeeded)
        {
            try
            {
                if (store.GetValue(in PInvoke.PKEY_AppUserModel_ID, out var value).Succeeded)
                {
                    var id = value.vt == VARENUM.VT_LPWSTR ? value.pwszVal.ToString() : null;
                    PInvoke.PropVariantClear(ref value);
                    if (!string.IsNullOrEmpty(id)) return id;
                }
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(store);
            }
        }

        // Explorer windows carry no id, and explorer.exe is no app's program; the taskbar files them under File Explorer.
        Span<char> name = stackalloc char[32];
        var length = PInvoke.GetClassName(hwnd, name);
        return name[..length].SequenceEqual("CabinetWClass") ? ExplorerId : null;
    }

    /// <summary>A packaged process's app id (Store apps and the like), and the .exe it runs.</summary>
    private static (string? AppId, string? Program) ProcessInfo(uint processId)
    {
        var process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process.IsNull) return (null, null);
        try
        {
            Span<char> buffer = stackalloc char[1024];
            var length = (uint)buffer.Length;
            // The id's length counts its terminating null.
            string? appId = PInvoke.GetApplicationUserModelId(process, ref length, buffer) == WIN32_ERROR.ERROR_SUCCESS
                ? new string(buffer[..((int)Math.Max(1, length) - 1)])
                : null;
            length = (uint)buffer.Length;
            string? program = PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref length)
                ? new string(buffer[..(int)length])
                : null;
            return (appId, program);
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }
}
