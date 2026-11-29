using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Launcher;

/// <summary>
/// A global shortcut: modifiers and a key, as RegisterHotKey takes them, or the Windows key tapped on its own
/// (Win with no key), which RegisterHotKey can't take.
/// </summary>
internal readonly record struct Shortcut(HOT_KEY_MODIFIERS Modifiers, VIRTUAL_KEY Key)
{
    /// <summary>The Windows key on its own, which opens Start.</summary>
    public static Shortcut WinKey { get; } = new(HOT_KEY_MODIFIERS.MOD_WIN, 0);

    public bool IsWinKey => this == WinKey;

    /// <summary>Parses "Win" (the key on its own), or "Alt+Space", "Ctrl+Shift+K", "Win+F2"…: at least one modifier, then one key.</summary>
    public static bool TryParse(string? text, out Shortcut shortcut)
    {
        shortcut = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!text.Contains('+') && parts[0].ToLowerInvariant() is "win" or "windows")
        {
            shortcut = WinKey;
            return true;
        }
        if (parts.Length < 2) return false;

        HOT_KEY_MODIFIERS modifiers = 0;
        foreach (var part in parts[..^1])
        {
            HOT_KEY_MODIFIERS flag = part.ToLowerInvariant() switch
            {
                "alt" => HOT_KEY_MODIFIERS.MOD_ALT,
                "ctrl" or "control" => HOT_KEY_MODIFIERS.MOD_CONTROL,
                "shift" => HOT_KEY_MODIFIERS.MOD_SHIFT,
                "win" or "windows" => HOT_KEY_MODIFIERS.MOD_WIN,
                _ => 0,
            };
            if (flag == 0) return false;
            modifiers |= flag;
        }

        var key = KeyCode(parts[^1]);
        if (key == 0) return false;
        shortcut = new Shortcut(modifiers, key);
        return true;
    }

    private static VIRTUAL_KEY KeyCode(string key)
    {
        var k = key.ToUpperInvariant();
        // A–Z and 0–9 are their own key codes (VK_A is 'A', VK_0 is '0').
        if (k.Length == 1 && k[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') return (VIRTUAL_KEY)k[0];
        if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k[1..], out var f) && f is >= 1 and <= 24) return VIRTUAL_KEY.VK_F1 + (ushort)(f - 1);
        return k switch
        {
            "SPACE" => VIRTUAL_KEY.VK_SPACE,
            "ENTER" or "RETURN" => VIRTUAL_KEY.VK_RETURN,
            "TAB" => VIRTUAL_KEY.VK_TAB,
            "`" or "BACKTICK" => VIRTUAL_KEY.VK_OEM_3,
            ";" => VIRTUAL_KEY.VK_OEM_1,
            "/" => VIRTUAL_KEY.VK_OEM_2,
            "." => VIRTUAL_KEY.VK_OEM_PERIOD,
            "," => VIRTUAL_KEY.VK_OEM_COMMA,
            _ => 0,
        };
    }
}
