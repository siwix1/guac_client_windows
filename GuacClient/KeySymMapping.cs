using System.Windows.Input;

namespace GuacClient;

/// <summary>
/// Maps WPF Key values to X11 keysym values for the Guacamole protocol.
/// </summary>
public static class KeySymMapping
{
    private static readonly Dictionary<Key, int> Map = new()
    {
        // Function keys
        [Key.F1]  = 0xFFBE, [Key.F2]  = 0xFFBF, [Key.F3]  = 0xFFC0, [Key.F4]  = 0xFFC1,
        [Key.F5]  = 0xFFC2, [Key.F6]  = 0xFFC3, [Key.F7]  = 0xFFC4, [Key.F8]  = 0xFFC5,
        [Key.F9]  = 0xFFC6, [Key.F10] = 0xFFC7, [Key.F11] = 0xFFC8, [Key.F12] = 0xFFC9,

        // Navigation
        [Key.Home]      = 0xFF50, [Key.Left]      = 0xFF51, [Key.Up]       = 0xFF52,
        [Key.Right]     = 0xFF53, [Key.Down]      = 0xFF54, [Key.Prior]    = 0xFF55, // PageUp
        [Key.Next]      = 0xFF56, [Key.End]       = 0xFF57, [Key.Insert]   = 0xFF63,
        [Key.Delete]    = 0xFFFF, [Key.Back]      = 0xFF08, [Key.Tab]      = 0xFF09,
        [Key.Return]    = 0xFF0D, [Key.Escape]    = 0xFF1B,

        // Modifiers
        [Key.LeftShift]   = 0xFFE1, [Key.RightShift]   = 0xFFE2,
        [Key.LeftCtrl]    = 0xFFE3, [Key.RightCtrl]    = 0xFFE4,
        [Key.LeftAlt]     = 0xFFE9, [Key.RightAlt]     = 0xFFEA,
        [Key.LWin]        = 0xFFEB, [Key.RWin]         = 0xFFEC,
        [Key.CapsLock]    = 0xFFE5, [Key.NumLock]      = 0xFF7F,
        [Key.Scroll]      = 0xFF14, [Key.PrintScreen]  = 0xFF61,
        [Key.Pause]       = 0xFF13,

        // Numpad
        [Key.NumPad0] = 0xFFB0, [Key.NumPad1] = 0xFFB1, [Key.NumPad2] = 0xFFB2,
        [Key.NumPad3] = 0xFFB3, [Key.NumPad4] = 0xFFB4, [Key.NumPad5] = 0xFFB5,
        [Key.NumPad6] = 0xFFB6, [Key.NumPad7] = 0xFFB7, [Key.NumPad8] = 0xFFB8,
        [Key.NumPad9] = 0xFFB9, [Key.Multiply] = 0xFFAA, [Key.Add]    = 0xFFAB,
        [Key.Subtract] = 0xFFAD, [Key.Decimal] = 0xFFAE, [Key.Divide] = 0xFFAF,

        // Space
        [Key.Space] = 0x0020,
    };

    public static int ToKeySym(Key key, bool shift)
    {
        if (Map.TryGetValue(key, out int sym))
            return sym;

        // Letters
        if (key >= Key.A && key <= Key.Z)
        {
            int lower = 0x61 + (key - Key.A); // 'a' = 0x61
            return shift ? lower - 0x20 : lower;
        }

        // Digits (main keyboard)
        if (key >= Key.D0 && key <= Key.D9)
        {
            if (!shift) return 0x30 + (key - Key.D0);
            // Shift+digit symbols (US layout)
            return (key - Key.D0) switch
            {
                0 => ')',
                1 => '!',
                2 => '@',
                3 => '#',
                4 => '$',
                5 => '%',
                6 => '^',
                7 => '&',
                8 => '*',
                9 => '(',
                _ => 0
            };
        }

        // OEM keys (US layout)
        return key switch
        {
            Key.OemMinus     => shift ? '_' : '-',
            Key.OemPlus      => shift ? '+' : '=',
            Key.OemOpenBrackets => shift ? '{' : '[',
            Key.OemCloseBrackets => shift ? '}' : ']',
            Key.OemPipe      => shift ? '|' : '\\',
            Key.OemSemicolon => shift ? ':' : ';',
            Key.OemQuotes    => shift ? '"' : '\'',
            Key.OemComma     => shift ? '<' : ',',
            Key.OemPeriod    => shift ? '>' : '.',
            Key.OemQuestion  => shift ? '?' : '/',
            Key.OemTilde     => shift ? '~' : '`',
            _ => 0
        };
    }
}
