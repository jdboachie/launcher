using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Launcher;

/// <summary>
/// A system-wide shortcut, on its own thread so it fires even while the UI thread is busy. Key combinations are
/// registered with RegisterHotKey. The Windows key on its own can't be, so for it a low-level keyboard hook watches
/// for a tap and opens the launcher in Start's place; Win+E, Win+L and the other shortcuts carry on as usual. The same
/// hook can take Win+R, which Windows keeps for its Run box, to open the launcher's Run in its place.
/// </summary>
internal sealed unsafe class HotKey : IDisposable
{
    private const int Id = 1;

    /// <summary>Marks the key events this class sends, so its hook lets them through untouched.</summary>
    private const nuint SentByUs = 0x4C4E4348;

    /// <summary>
    /// An unassigned virtual key (0xE8, which has no VK_ name). Pressed before the Windows key comes up, it makes the
    /// tap look like part of a shortcut to Windows, so Start stays closed; apps ignore it. AutoHotkey's "menu mask
    /// key" does the same.
    /// </summary>
    private const VIRTUAL_KEY MaskKey = (VIRTUAL_KEY)0xE8;

    private readonly Shortcut _shortcut;
    private readonly Action _pressed;
    private readonly Action? _runPressed;
    private readonly WinKeyTap _tap;
    private HOOKPROC? _hookProc; // Kept in a field: Windows calls it long after it's passed in.
    private HHOOK _hook;
    private Thread? _thread;
    private uint _threadId;
    private bool _ready;

    /// <param name="runPressed">Called for Win+R, which is then taken from Windows; null leaves Win+R to Windows.</param>
    public HotKey(Shortcut shortcut, Action pressed, Action? runPressed = null)
    {
        _shortcut = shortcut;
        _pressed = pressed;
        _runPressed = runPressed;
        _tap = new WinKeyTap(takeRun: runPressed is not null);
    }

    /// <summary>False when the shortcut couldn't be set up, as when another app already holds it.</summary>
    public bool Start()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Hotkey" };
        _thread.Start();
        ready.Wait();
        return _ready;
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = PInvoke.GetCurrentThreadId();
        PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        if (_shortcut.IsWinKey || _runPressed is not null)
        {
            _hookProc = OnKey;
            _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _hookProc, (HINSTANCE)PInvoke.GetModuleHandle((string?)null).Value, 0);
        }
        // Without the hook, Win+R is just left to Windows; the shortcut that opens the launcher is what has to work.
        var registered = !_shortcut.IsWinKey && PInvoke.RegisterHotKey(HWND.Null, Id, _shortcut.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, (uint)_shortcut.Key);
        _ready = _shortcut.IsWinKey ? !_hook.IsNull : registered;
        ready.Set();
        if (!_ready)
        {
            if (!_hook.IsNull) PInvoke.UnhookWindowsHookEx(_hook);
            return;
        }

        // The hook is called through this loop, so it has to keep running, and each call has to be quick: Windows
        // drops a low-level hook that keeps keystrokes waiting.
        try
        {
            while (PInvoke.GetMessage(out var message, HWND.Null, 0, 0) > 0)
                if (message.message == PInvoke.WM_HOTKEY) _pressed();
        }
        finally
        {
            if (!_hook.IsNull) PInvoke.UnhookWindowsHookEx(_hook);
            if (registered) PInvoke.UnregisterHotKey(HWND.Null, Id);
        }
    }

    private LRESULT OnKey(int code, WPARAM message, LPARAM data)
    {
        if (code == PInvoke.HC_ACTION)
        {
            var key = (KBDLLHOOKSTRUCT*)data.Value;
            if (key->dwExtraInfo != SentByUs)
            {
                var vk = (VIRTUAL_KEY)key->vkCode;
                var down = (uint)message.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
                switch (down ? _tap.KeyDown(vk) : _tap.KeyUp(vk))
                {
                    case KeyVerdict.Take:
                        return (LRESULT)1;
                    case KeyVerdict.Tap when _shortcut.IsWinKey:
                        // Hold this key-up back and send it again after the mask key, so Windows sees them in that
                        // order. If Windows won't take them (an admin app is in front), let it through: Start opens.
                        var extended = key->flags.HasFlag(KBDLLHOOKSTRUCT_FLAGS.LLKHF_EXTENDED);
                        if (Native.SendKeys(SentByUs,
                                new Native.KeyEvent(MaskKey),
                                new Native.KeyEvent(MaskKey, Up: true),
                                new Native.KeyEvent(vk, (ushort)key->scanCode, extended, Up: true)))
                        {
                            _pressed();
                            return (LRESULT)1;
                        }
                        break;
                    case KeyVerdict.Run:
                        // R is kept from Windows, and the mask key pressed in its place, so letting go of Win doesn't
                        // open Start either: Windows sees Win+mask, a shortcut. If Windows won't take the mask key
                        // (an admin app is in front), Win+R goes through: Windows' Run box opens.
                        if (Native.SendKeys(SentByUs, new Native.KeyEvent(MaskKey), new Native.KeyEvent(MaskKey, Up: true)))
                        {
                            _runPressed?.Invoke();
                            return (LRESULT)1;
                        }
                        _tap.GiveBack();
                        break;
                }
            }
        }
        return PInvoke.CallNextHookEx(_hook, code, message, data);
    }

    public void Dispose()
    {
        if (_threadId == 0) return;
        PInvoke.PostThreadMessage(_threadId, PInvoke.WM_QUIT, default, default);
        _thread?.Join(TimeSpan.FromSeconds(1));
        _threadId = 0;
    }
}
