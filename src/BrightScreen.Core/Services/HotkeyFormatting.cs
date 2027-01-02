namespace BrightScreen.Core.Services;

/// <summary>
/// Validates and formats Win32 RegisterHotKey modifier masks and virtual-key codes into crisp
/// human-readable shortcut labels (e.g. "Ctrl+Alt+R", "Ctrl+Shift+F12", "Alt+Home").
/// </summary>
public static class HotkeyFormatting
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    public const uint DefaultResetModifiers = ModControl | ModAlt;
    public const uint DefaultResetVirtualKey = 0x52; // 'R'

    public static bool IsValidBinding(uint modifiers, uint vk)
    {
        uint cleanMods = modifiers & (ModAlt | ModControl | ModShift | ModWin);
        if (cleanMods == 0) return false;
        if (vk == 0 || vk > 0xFE) return false;

        // Reject standalone modifier keys and Escape
        if (vk is 0x10 or 0x11 or 0x12 or 0x1B or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5)
        {
            return false;
        }

        return true;
    }

    public static string Format(uint modifiers, uint vk)
    {
        if (!IsValidBinding(modifiers, vk))
        {
            return "Ctrl+Alt+R";
        }

        var parts = new List<string>(4);
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(FormatVirtualKey(vk));
        return string.Join("+", parts);
    }

    public static string FormatVirtualKey(uint vk)
    {
        if (vk is >= 0x41 and <= 0x5A) return ((char)vk).ToString(); // A-Z
        if (vk is >= 0x30 and <= 0x39) return ((char)vk).ToString(); // 0-9
        if (vk is >= 0x70 and <= 0x87) return $"F{vk - 0x6F}";        // F1-F24
        if (vk is >= 0x60 and <= 0x69) return $"Num{vk - 0x60}";     // Num0-Num9

        return vk switch
        {
            0x08 => "Backspace",
            0x09 => "Tab",
            0x0D => "Enter",
            0x20 => "Space",
            0x21 => "PgUp",
            0x22 => "PgDn",
            0x23 => "End",
            0x24 => "Home",
            0x25 => "←",
            0x26 => "↑",
            0x27 => "→",
            0x28 => "↓",
            0x2D => "Ins",
            0x2E => "Del",
            0xBA => ";",
            0xBB => "=",
            0xBC => ",",
            0xBD => "-",
            0xBE => ".",
            0xBF => "/",
            0xC0 => "`",
            0xDB => "[",
            0xDC => "\\",
            0xDD => "]",
            0xDE => "'",
            _ => $"0x{vk:X2}"
        };
    }
}
