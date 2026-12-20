using System.Globalization;

namespace Cinder.DesignTokens;

public enum TokenKind
{
    // <SolidColorBrush x:Key="Brush.…" Color="…" />
    Brush,

    // <Color x:Key="…">…</Color>
    Colour,

    // <sys:Double x:Key="…">…</sys:Double>
    Number,

    // <sys:Boolean x:Key="…">…</sys:Boolean>
    Flag,

    // <RadialGradientBrush> with three stops: the centre, the middle and the edge.
    Glow,
}

// One palette entry: a colour, a number, a flag or the glow's three colours, according to its kind.
public sealed record TokenValue(TokenKind Kind, Rgba Colour = default, double Number = 0, bool Flag = false, IReadOnlyList<Rgba>? Stops = null)
{
    public static TokenValue Brush(Rgba colour) => new(TokenKind.Brush, colour);

    public static TokenValue OfColour(Rgba colour) => new(TokenKind.Colour, colour);

    public static TokenValue OfNumber(double number) => new(TokenKind.Number, Number: number);

    public static TokenValue OfFlag(bool flag) => new(TokenKind.Flag, Flag: flag);

    public static TokenValue OfGlow(Rgba centre, Rgba middle, Rgba edge) => new(TokenKind.Glow, Stops: [centre, middle, edge]);

    public string Text => Kind switch
    {
        TokenKind.Brush or TokenKind.Colour => Colour.ToString(),
        TokenKind.Number => Number.ToString("0.###", CultureInfo.InvariantCulture),
        TokenKind.Flag => Flag ? "True" : "False",
        _ => string.Join(" ", Stops!),
    };

    public bool SameAs(TokenValue? other) =>
        other is not null && Kind == other.Kind && Colour == other.Colour && Number == other.Number && Flag == other.Flag
            && (Stops is null ? other.Stops is null : other.Stops is not null && Stops.SequenceEqual(other.Stops));
}

// The keys of a palette file by name. Every theme defines every key (a test checks it).
public sealed class Palette
{
    private readonly Dictionary<string, TokenValue> _values = new(StringComparer.Ordinal);

    public IEnumerable<string> Keys => _values.Keys;

    public int Count => _values.Count;

    public TokenValue this[string key]
    {
        get => _values.TryGetValue(key, out var value) ? value : throw new KeyNotFoundException($"The palette has no key '{key}'.");
        set => _values[key] = value;
    }

    public bool Contains(string key) => _values.ContainsKey(key);

    public Rgba Colour(string key) => this[key].Colour;

    public bool IsDark => this[PaletteLayout.IsDark].Flag;
}
