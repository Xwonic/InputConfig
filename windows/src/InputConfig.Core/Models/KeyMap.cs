namespace InputConfig.Core.Models;

/// <summary>Presets store keys as USB HID usage codes (the same on every OS). This maps them to Windows virtual-key codes.</summary>
public static class KeyMap
{
    public const int VK_LCONTROL = 0xA2, VK_LSHIFT = 0xA0, VK_LMENU = 0xA4, VK_LWIN = 0x5B,
        VK_RCONTROL = 0xA3, VK_RSHIFT = 0xA1, VK_RMENU = 0xA5, VK_RWIN = 0x5C;

    /// <summary>The Mac's Command key has no twin on Windows. Command shortcuts (Cmd+C, Cmd+Z, Cmd+Tab...) are
    /// Ctrl shortcuts on Windows, so Control is the default; Windows key is the alternative.</summary>
    public static int? HidToVk(int hid, bool commandIsControl = true)
    {
        if (hid >= 4 && hid <= 29) return 0x41 + (hid - 4);          // A-Z
        if (hid >= 30 && hid <= 38) return 0x31 + (hid - 30);        // 1-9
        if (hid == 39) return 0x30;                                  // 0
        if (hid >= 58 && hid <= 69) return 0x70 + (hid - 58);        // F1-F12
        if (hid >= 104 && hid <= 115) return 0x7C + (hid - 104);     // F13-F24
        if (hid >= 89 && hid <= 97) return 0x61 + (hid - 89);        // keypad 1-9
        return hid switch
        {
            40 => 0x0D, 41 => 0x1B, 42 => 0x08, 43 => 0x09, 44 => 0x20,
            45 => 0xBD, 46 => 0xBB, 47 => 0xDB, 48 => 0xDD, 49 => 0xDC, 50 => 0xDE,
            51 => 0xBA, 52 => 0xDE, 53 => 0xC0, 54 => 0xBC, 55 => 0xBE, 56 => 0xBF,
            57 => 0x14, 70 => 0x2C, 71 => 0x91, 72 => 0x13, 73 => 0x2D, 74 => 0x24, 75 => 0x21, 76 => 0x2E,
            77 => 0x23, 78 => 0x22, 79 => 0x27, 80 => 0x25, 81 => 0x28, 82 => 0x26,
            83 => 0x90, 84 => 0x6F, 85 => 0x6A, 86 => 0x6D, 87 => 0x6B, 88 => 0x0D, 98 => 0x60, 99 => 0x6E,
            101 => 0x5D,
            224 => VK_LCONTROL, 225 => VK_LSHIFT, 226 => VK_LMENU,
            227 => commandIsControl ? VK_LCONTROL : VK_LWIN,
            228 => VK_RCONTROL, 229 => VK_RSHIFT, 230 => VK_RMENU,
            231 => commandIsControl ? VK_RCONTROL : VK_RWIN,
            _ => null,
        };
    }

    /// <summary>Keys that need the extended-key flag in SendInput.</summary>
    public static bool IsExtended(int vk) => vk is 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2C or 0x2D or 0x2E
        or 0x5B or 0x5C or 0x5D or 0x6F or 0x90 or 0xA3 or 0xA5;

    public static string Name(int hid)
    {
        if (hid >= 4 && hid <= 29) return ((char)('A' + hid - 4)).ToString();
        if (hid >= 30 && hid <= 38) return (hid - 29).ToString();
        if (hid == 39) return "0";
        if (hid >= 58 && hid <= 69) return $"F{hid - 57}";
        if (hid >= 104 && hid <= 115) return $"F{hid - 91}";
        return hid switch
        {
            40 => "Enter", 41 => "Escape", 42 => "Backspace", 43 => "Tab", 44 => "Space", 45 => "-", 46 => "=", 47 => "[",
            48 => "]", 49 => "\\", 51 => ";", 52 => "'", 53 => "`", 54 => ",", 55 => ".", 56 => "/", 57 => "Caps Lock",
            70 => "Print Screen", 73 => "Insert", 74 => "Home", 75 => "Page Up", 76 => "Delete", 77 => "End", 78 => "Page Down",
            79 => "Right", 80 => "Left", 81 => "Down", 82 => "Up", 101 => "Menu",
            224 => "Ctrl (Left)", 225 => "Shift (Left)", 226 => "Alt (Left)", 227 => "Command/Ctrl (Left)",
            228 => "Ctrl (Right)", 229 => "Shift (Right)", 230 => "Alt (Right)", 231 => "Command/Ctrl (Right)",
            _ => $"Key {hid}",
        };
    }

    /// <summary>Keys offered by the editor's key picker, in HID codes.</summary>
    public static IEnumerable<(int Hid, string Name)> Pickable()
    {
        int[] ranges = { 4, 29, 30, 39, 40, 57, 58, 69, 70, 82, 101, 101, 224, 231 };
        for (int i = 0; i < ranges.Length; i += 2)
            for (int h = ranges[i]; h <= ranges[i + 1]; h++)
                if (HidToVk(h) != null) yield return (h, Name(h));
    }
}
