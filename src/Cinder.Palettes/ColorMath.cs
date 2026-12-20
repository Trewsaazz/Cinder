namespace Cinder.DesignTokens;

// Colour arithmetic for the palettes: WCAG 2.x contrast, and mixing, lightening and darkening in OKLab
// (Björn Ottosson's perceptual space), so a shade of a colour keeps its hue.
public static class ColorMath
{
    public readonly record struct Oklab(double L, double A, double B);

    public readonly record struct Oklch(double L, double C, double H);

    // ---- WCAG ----

    public static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    public static double Luminance(Rgba colour) =>
        0.2126 * Linear(colour.R) + 0.7152 * Linear(colour.G) + 0.0722 * Linear(colour.B);

    // The colour as it looks over an opaque background.
    public static Rgba Over(Rgba foreground, Rgba background)
    {
        if (foreground.IsOpaque)
            return foreground;
        var a = foreground.A / 255.0;
        byte Channel(byte f, byte b) => (byte)Math.Round(f * a + b * (1 - a));
        return new Rgba(Channel(foreground.R, background.R), Channel(foreground.G, background.G), Channel(foreground.B, background.B));
    }

    // WCAG contrast ratio, 1 to 21. A translucent foreground is judged as it looks over the background.
    public static double Contrast(Rgba foreground, Rgba background)
    {
        var a = Luminance(Over(foreground, background));
        var b = Luminance(background);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    // ---- OKLab ----

    public static Oklab ToOklab(Rgba colour)
    {
        double r = Linear(colour.R), g = Linear(colour.G), b = Linear(colour.B);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return new Oklab(
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    // Linear sRGB of an OKLab colour, not yet limited to the gamut.
    private static (double R, double G, double B) ToLinearRgb(Oklab c)
    {
        var l = Math.Pow(c.L + 0.3963377774 * c.A + 0.2158037573 * c.B, 3);
        var m = Math.Pow(c.L - 0.1055613458 * c.A - 0.0638541728 * c.B, 3);
        var s = Math.Pow(c.L - 0.0894841775 * c.A - 1.2914855480 * c.B, 3);
        return (
            4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
            -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
    }

    private static bool InGamut((double R, double G, double B) c) =>
        c.R is >= -0.0005 and <= 1.0005 && c.G is >= -0.0005 and <= 1.0005 && c.B is >= -0.0005 and <= 1.0005;

    private static byte Encode(double linear)
    {
        var c = Math.Clamp(linear, 0, 1);
        var s = c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;
        return (byte)Math.Round(Math.Clamp(s, 0, 1) * 255);
    }

    public static Rgba FromOklab(Oklab c, byte alpha = 255)
    {
        var (r, g, b) = ToLinearRgb(c);
        return new Rgba(Encode(r), Encode(g), Encode(b), alpha);
    }

    public static Oklch ToOklch(Rgba colour)
    {
        var lab = ToOklab(colour);
        return new Oklch(lab.L, Math.Sqrt(lab.A * lab.A + lab.B * lab.B), Math.Atan2(lab.B, lab.A));
    }

    // Keeps the hue and the lightness and gives up chroma until the colour fits the sRGB gamut.
    public static Rgba FromOklch(Oklch c, byte alpha = 255)
    {
        var chroma = c.C;
        for (var i = 0; i < 40; i++)
        {
            var lab = new Oklab(c.L, chroma * Math.Cos(c.H), chroma * Math.Sin(c.H));
            if (InGamut(ToLinearRgb(lab)))
                return FromOklab(lab, alpha);
            chroma *= 0.93;
        }

        return FromOklab(new Oklab(c.L, 0, 0), alpha);
    }

    // `amount` of the way from a to b, in OKLab; the alpha is mixed too.
    public static Rgba Mix(Rgba a, Rgba b, double amount)
    {
        var x = ToOklab(a);
        var y = ToOklab(b);
        var lab = new Oklab(x.L + (y.L - x.L) * amount, x.A + (y.A - x.A) * amount, x.B + (y.B - x.B) * amount);
        return FromOklab(lab, (byte)Math.Round(a.A + (b.A - a.A) * amount));
    }

    public static Rgba WithAlpha(Rgba colour, double alpha) =>
        colour with { A = (byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255, MidpointRounding.AwayFromZero) };

    // The same hue and chroma with the lightness moved by `delta` (positive lighter).
    public static Rgba ShiftLightness(Rgba colour, double delta)
    {
        var c = ToOklch(colour);
        return FromOklch(c with { L = Math.Clamp(c.L + delta, 0, 1) }, colour.A);
    }

    // The perceptual lightness of a colour, 0 (black) to 1 (white): OKLab's L.
    public static double Lightness(Rgba colour) => ToOklab(colour).L;

    // The distance between two colours in OKLab.
    public static double Distance(Rgba a, Rgba b)
    {
        var x = ToOklab(a);
        var y = ToOklab(b);
        return Math.Sqrt(Math.Pow(x.L - y.L, 2) + Math.Pow(x.A - y.A, 2) + Math.Pow(x.B - y.B, 2));
    }

    // The colour itself when it already reaches `target` on every background; otherwise the nearest shade
    // of the same hue and chroma that does, found by moving the lightness one way (`lighter`) in small steps
    // (the extreme, white or black, if nothing in between reaches it).
    public static Rgba Reach(Rgba colour, IReadOnlyList<Rgba> backgrounds, double target, bool lighter)
    {
        bool Reaches(Rgba c) => backgrounds.All(b => Contrast(c, b) >= target);
        if (Reaches(colour))
            return colour;

        var start = ToOklch(colour);
        const double step = 0.004;
        for (var l = start.L; lighter ? l <= 1 : l >= 0; l += lighter ? step : -step)
        {
            var candidate = FromOklch(start with { L = Math.Clamp(l, 0, 1) }, colour.A);
            if (Reaches(candidate))
                return candidate;
        }

        return lighter ? Rgba.White : Rgba.Black;
    }

    // The weakest shade of the colour that still reaches `target` on every background: the colour is first made
    // strong enough (as Reach does), then moved toward the backgrounds in small steps while it still reaches the
    // target. For outlines that must be visible but quiet.
    public static Rgba Settle(Rgba colour, IReadOnlyList<Rgba> backgrounds, double target, bool backgroundsAreDark)
    {
        bool Reaches(Rgba c) => backgrounds.All(b => Contrast(c, b) >= target);
        var best = Reach(colour, backgrounds, target, lighter: backgroundsAreDark);
        var start = ToOklch(best);
        const double step = 0.004;
        for (var l = start.L; backgroundsAreDark ? l >= 0 : l <= 1; l += backgroundsAreDark ? -step : step)
        {
            var candidate = FromOklch(start with { L = Math.Clamp(l, 0, 1) }, colour.A);
            if (!Reaches(candidate))
                break;
            best = candidate;
        }

        return best;
    }
}
