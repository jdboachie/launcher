namespace Launcher;

/// <summary>A global shortcut as RegisterHotKey takes it: MOD_* flags and a virtual-key code.</summary>
public readonly record struct Shortcut(uint Modifiers, uint Key)
{
    public const uint Alt = 0x1;
    public const uint Ctrl = 0x2;
    public const uint Shift = 0x4;
    public const uint Win = 0x8;

    /// <summary>Parses "Alt+Space", "Ctrl+Shift+K", "Win+F2"… At least one modifier, then one key.</summary>
    public static bool TryParse(string? text, out Shortcut shortcut)
    {
        shortcut = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;

        uint modifiers = 0;
        foreach (var part in parts[..^1])
        {
            var flag = part.ToLowerInvariant() switch
            {
                "alt" => Alt,
                "ctrl" or "control" => Ctrl,
                "shift" => Shift,
                "win" or "windows" => Win,
                _ => 0u,
            };
            if (flag == 0) return false;
            modifiers |= flag;
        }

        var key = KeyCode(parts[^1]);
        if (key == 0) return false;
        shortcut = new Shortcut(modifiers, key);
        return true;
    }

    private static uint KeyCode(string key)
    {
        var k = key.ToUpperInvariant();
        if (k.Length == 1 && k[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') return k[0];
        if (k.Length >= 2 && k[0] == 'F' && int.TryParse(k[1..], out var f) && f is >= 1 and <= 24) return (uint)(0x70 + f - 1);
        return k switch
        {
            "SPACE" => 0x20,
            "ENTER" or "RETURN" => 0x0D,
            "TAB" => 0x09,
            "`" or "BACKTICK" => 0xC0,
            ";" => 0xBA,
            "/" => 0xBF,
            "." => 0xBE,
            "," => 0xBC,
            _ => 0,
        };
    }
}
