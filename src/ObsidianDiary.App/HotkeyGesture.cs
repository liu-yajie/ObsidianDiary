namespace ObsidianDiary.App;

internal sealed record HotkeyGesture(uint Modifiers, uint VirtualKey, string Display)
{
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;

    public static HotkeyGesture Parse(string text)
    {
        var parts = (text ?? string.Empty)
            .Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            throw new InvalidOperationException("快捷键至少需要一个修饰键和一个按键。");
        }

        uint modifiers = 0;
        var keyText = string.Empty;
        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= ModControl;
                    break;
                case "ALT":
                    modifiers |= ModAlt;
                    break;
                case "SHIFT":
                    modifiers |= ModShift;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= ModWin;
                    break;
                default:
                    keyText = part.ToUpperInvariant();
                    break;
            }
        }

        if (modifiers == 0 || string.IsNullOrWhiteSpace(keyText))
        {
            throw new InvalidOperationException("快捷键格式无效。");
        }

        var virtualKey = keyText switch
        {
            "SPACE" => 0x20u,
            "ENTER" => 0x0Du,
            "ESC" or "ESCAPE" => 0x1Bu,
            _ when keyText.Length == 1 && char.IsAsciiLetterOrDigit(keyText[0]) =>
                (uint)char.ToUpperInvariant(keyText[0]),
            _ when keyText.StartsWith('F')
                   && int.TryParse(keyText[1..], out var functionKey)
                   && functionKey is >= 1 and <= 24 =>
                (uint)(0x70 + functionKey - 1),
            _ => throw new InvalidOperationException("快捷键只支持字母、数字、空格和 F1-F24。")
        };

        return new HotkeyGesture(
            modifiers,
            virtualKey,
            (text ?? string.Empty).Trim());
    }
}
