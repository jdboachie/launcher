using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Launcher;

/// <summary>A system-wide shortcut, registered on its own thread so it fires even while the UI thread is busy.</summary>
internal sealed class HotKey : IDisposable
{
    private const int Id = 1;

    private readonly Shortcut _shortcut;
    private readonly Action _pressed;
    private Thread? _thread;
    private uint _threadId;
    private bool _registered;

    public HotKey(Shortcut shortcut, Action pressed)
    {
        _shortcut = shortcut;
        _pressed = pressed;
    }

    /// <summary>False when another app already holds the shortcut.</summary>
    public bool Start()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Hotkey" };
        _thread.Start();
        ready.Wait();
        return _registered;
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = PInvoke.GetCurrentThreadId();
        PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        _registered = PInvoke.RegisterHotKey(HWND.Null, Id, _shortcut.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, (uint)_shortcut.Key);
        ready.Set();
        if (!_registered) return;

        try
        {
            while (PInvoke.GetMessage(out var message, HWND.Null, 0, 0) > 0)
                if (message.message == PInvoke.WM_HOTKEY) _pressed();
        }
        finally
        {
            PInvoke.UnregisterHotKey(HWND.Null, Id);
        }
    }

    public void Dispose()
    {
        if (_threadId == 0) return;
        PInvoke.PostThreadMessage(_threadId, PInvoke.WM_QUIT, default, default);
        _thread?.Join(TimeSpan.FromSeconds(1));
        _threadId = 0;
    }
}
