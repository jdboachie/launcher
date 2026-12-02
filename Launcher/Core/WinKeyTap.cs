using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Launcher;

/// <summary>What the keyboard hook does with a key event (see <see cref="WinKeyTap"/>).</summary>
internal enum KeyVerdict
{
    /// <summary>Let it through.</summary>
    Pass,

    /// <summary>Keep it from Windows and the app in front: part of a shortcut already taken.</summary>
    Take,

    /// <summary>This key-up ends a tap of the Windows key: open the launcher, in Start's place.</summary>
    Tap,

    /// <summary>Win+R: take it, and open the launcher's Run in place of Windows' Run box.</summary>
    Run,
}

/// <summary>
/// Tells a tap of the Windows key on its own (what opens Start) from Win held for a shortcut such as Win+E:
/// a tap is Win going down and up with no other key pressed in between. With <paramref name="takeRun"/>, Win+R is
/// taken too: R as the first key after Win, its repeats and its release. Fed every key event, in order.
/// </summary>
internal sealed class WinKeyTap(bool takeRun = false)
{
    private bool _held;
    private bool _otherKeyPressed;
    private bool _rTaken;

    public static bool IsWin(VIRTUAL_KEY key) => key is VIRTUAL_KEY.VK_LWIN or VIRTUAL_KEY.VK_RWIN;

    public KeyVerdict KeyDown(VIRTUAL_KEY key)
    {
        if (key == VIRTUAL_KEY.VK_R && _rTaken) return KeyVerdict.Take;
        if (IsWin(key))
        {
            if (!_held) (_held, _otherKeyPressed) = (true, false); // Held keys repeat; only the first press counts.
            return KeyVerdict.Pass;
        }
        var first = _held && !_otherKeyPressed;
        _otherKeyPressed |= _held;
        if (!(takeRun && first && key == VIRTUAL_KEY.VK_R)) return KeyVerdict.Pass;
        _rTaken = true;
        return KeyVerdict.Run;
    }

    /// <summary>Win+R couldn't be taken after all: R's repeats and release go through, so Windows' Run box opens.</summary>
    public void GiveBack() => _rTaken = false;

    public KeyVerdict KeyUp(VIRTUAL_KEY key)
    {
        if (key == VIRTUAL_KEY.VK_R && _rTaken)
        {
            _rTaken = false;
            return KeyVerdict.Take;
        }
        if (!IsWin(key)) return KeyVerdict.Pass;
        var tapped = _held && !_otherKeyPressed;
        _held = false;
        return tapped ? KeyVerdict.Tap : KeyVerdict.Pass;
    }
}
