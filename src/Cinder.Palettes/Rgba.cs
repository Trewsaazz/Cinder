using System.Globalization;

namespace Cinder.DesignTokens;

// An sRGB colour with alpha, written the way WPF writes it: #RRGGBB, or #AARRGGBB when not opaque.
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Rgba White = new(255, 255, 255);
    public static readonly Rgba Black = new(0, 0, 0);

    public bool IsOpaque => A == 255;

    public static Rgba Parse(string text)
    {
        var hex = text.Trim().TrimStart('#');
        if (hex.Length is not (6 or 8) || !hex.All(Uri.IsHexDigit))
            throw new FormatException($"'{text}' is not a colour (#RRGGBB or #AARRGGBB).");

        byte Byte(int index) => byte.Parse(hex.AsSpan(index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return hex.Length == 6
            ? new Rgba(Byte(0), Byte(2), Byte(4))
            : new Rgba(Byte(2), Byte(4), Byte(6), Byte(0));
    }

    public override string ToString() => IsOpaque ? $"#{R:X2}{G:X2}{B:X2}" : $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}
