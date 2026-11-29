using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Launcher;

/// <summary>
/// Tells a tap of the Windows key on its own (what opens Start) from Win held for a shortcut such as Win+E:
/// a tap is Win going down and up with no other key pressed in between. Fed every key event, in order.
/// </summary>
internal sealed class WinKeyTap
{
    private bool _held;
    private bool _otherKeyPressed;

    public static bool IsWin(VIRTUAL_KEY key) => key is VIRTUAL_KEY.VK_LWIN or VIRTUAL_KEY.VK_RWIN;

    public void KeyDown(VIRTUAL_KEY key)
    {
        if (!IsWin(key)) _otherKeyPressed |= _held;
        else if (!_held) (_held, _otherKeyPressed) = (true, false); // Held keys repeat; only the first press counts.
    }

    /// <summary>True when this key-up ends a tap of the Windows key.</summary>
    public bool KeyUp(VIRTUAL_KEY key)
    {
        if (!IsWin(key)) return false;
        var tapped = _held && !_otherKeyPressed;
        _held = false;
        return tapped;
    }
}
