using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Launcher;

/// <summary>
/// A system-wide shortcut, on its own thread so it fires even while the UI thread is busy. Key combinations are
/// registered with RegisterHotKey. The Windows key on its own can't be, so for it a low-level keyboard hook watches
/// for a tap and opens the launcher in Start's place; Win+E, Win+L and the other shortcuts carry on as usual.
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
    private readonly WinKeyTap _tap = new();
    private HOOKPROC? _hookProc; // Kept in a field: Windows calls it long after it's passed in.
    private HHOOK _hook;
    private Thread? _thread;
    private uint _threadId;
    private bool _ready;

    public HotKey(Shortcut shortcut, Action pressed)
    {
        _shortcut = shortcut;
        _pressed = pressed;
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
        if (_shortcut.IsWinKey)
        {
            _hookProc = OnKey;
            _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _hookProc, (HINSTANCE)PInvoke.GetModuleHandle((string?)null).Value, 0);
            _ready = !_hook.IsNull;
        }
        else
        {
            _ready = PInvoke.RegisterHotKey(HWND.Null, Id, _shortcut.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, (uint)_shortcut.Key);
        }
        ready.Set();
        if (!_ready) return;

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
            else PInvoke.UnregisterHotKey(HWND.Null, Id);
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
                switch ((uint)message.Value)
                {
                    case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN:
                        _tap.KeyDown(vk);
                        break;
                    case PInvoke.WM_KEYUP or PInvoke.WM_SYSKEYUP when _tap.KeyUp(vk):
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
