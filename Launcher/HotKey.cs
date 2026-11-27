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
        _threadId = Native.GetCurrentThreadId();
        Native.PeekMessage(out _, IntPtr.Zero, 0, 0, Native.PM_NOREMOVE);
        _registered = Native.RegisterHotKey(IntPtr.Zero, Id, _shortcut.Modifiers | Native.MOD_NOREPEAT, _shortcut.Key);
        ready.Set();
        if (!_registered) return;

        try
        {
            while (Native.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
                if (message.message == Native.WM_HOTKEY) _pressed();
        }
        finally
        {
            Native.UnregisterHotKey(IntPtr.Zero, Id);
        }
    }

    public void Dispose()
    {
        if (_threadId == 0) return;
        Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(TimeSpan.FromSeconds(1));
        _threadId = 0;
    }
}
