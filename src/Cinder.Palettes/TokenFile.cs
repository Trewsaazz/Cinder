using System.Globalization;
using System.Text.Json;

namespace Cinder.DesignTokens;

// The seven colours a theme is built from; everything else in its palette is derived from them
// (PaletteDeriver), unless the theme overrides it.
public sealed record ThemeSeeds(Rgba Canvas, Rgba Panel, Rgba Elevated, Rgba Border, Rgba Text, Rgba Muted, Rgba Accent);

public sealed record ThemeDefinition(
    string Name, bool IsDark, string Tagline, ThemeSeeds Seeds, IReadOnlyDictionary<string, TokenValue> Overrides);

// A group of named sizes written to Metrics.xaml: a CornerRadius, a Double or a Thickness each.
public sealed record MetricGroup(string Comment, string Prefix, string Element, IReadOnlyList<KeyValuePair<string, string>> Values);

public sealed record TokenFile(IReadOnlyList<ThemeDefinition> Themes, IReadOnlyList<MetricGroup> Metrics)
{
    public static readonly string[] SeedNames = ["canvas", "panel", "elevated", "border", "text", "muted", "accent"];

    public static TokenFile Load(string path) => Parse(File.ReadAllText(path), path);

    public static TokenFile Parse(string json, string source = "design-tokens.json")
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = document.RootElement;
        var themes = new List<ThemeDefinition>();
        foreach (var element in root.GetProperty("themes").EnumerateArray())
            themes.Add(ParseTheme(element, source));

        var duplicate = themes.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new FormatException($"{source}: theme '{duplicate.Key}' is defined twice.");

        return new TokenFile(themes, ParseMetrics(root.GetProperty("metrics")));
    }

    private static ThemeDefinition ParseTheme(JsonElement element, string source)
    {
        var name = element.GetProperty("name").GetString() ?? throw new FormatException($"{source}: a theme has no name.");
        var kind = element.GetProperty("kind").GetString();
        if (kind is not ("dark" or "light"))
            throw new FormatException($"{source}: theme '{name}' needs kind \"dark\" or \"light\".");

        var seeds = element.GetProperty("seeds");
        foreach (var seed in SeedNames)
            if (!seeds.TryGetProperty(seed, out _))
                throw new FormatException($"{source}: theme '{name}' lacks the seed '{seed}'.");
        foreach (var property in seeds.EnumerateObject())
            if (!SeedNames.Contains(property.Name))
                throw new FormatException($"{source}: theme '{name}' has an unknown seed '{property.Name}'.");

        Rgba Seed(string seed) => Rgba.Parse(seeds.GetProperty(seed).GetString()!);
        var overrides = new Dictionary<string, TokenValue>(StringComparer.Ordinal);
        if (element.TryGetProperty("overrides", out var overrideElement))
        {
            foreach (var property in overrideElement.EnumerateObject())
            {
                if (!PaletteLayout.Kinds.TryGetValue(property.Name, out var tokenKind))
                    throw new FormatException($"{source}: theme '{name}' overrides the unknown key '{property.Name}'.");
                overrides[property.Name] = ParseValue(property.Value, tokenKind, $"{source}: {name}: {property.Name}");
            }
        }

        return new ThemeDefinition(
            name, kind == "dark", element.TryGetProperty("tagline", out var tagline) ? tagline.GetString() ?? string.Empty : string.Empty,
            new ThemeSeeds(Seed("canvas"), Seed("panel"), Seed("elevated"), Seed("border"), Seed("text"), Seed("muted"), Seed("accent")),
            overrides);
    }

    private static TokenValue ParseValue(JsonElement value, TokenKind kind, string where) => kind switch
    {
        TokenKind.Brush => TokenValue.Brush(Rgba.Parse(Text(value, where))),
        TokenKind.Colour => TokenValue.OfColour(Rgba.Parse(Text(value, where))),
        TokenKind.Number => value.ValueKind == JsonValueKind.Number ? TokenValue.OfNumber(value.GetDouble()) : throw new FormatException($"{where} needs a number."),
        TokenKind.Flag => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? TokenValue.OfFlag(value.GetBoolean()) : throw new FormatException($"{where} needs true or false."),
        _ => value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 3
            ? TokenValue.OfGlow(Rgba.Parse(value[0].GetString()!), Rgba.Parse(value[1].GetString()!), Rgba.Parse(value[2].GetString()!))
            : throw new FormatException($"{where} needs three colours."),
    };

    private static string Text(JsonElement value, string where) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new FormatException($"{where} needs a colour such as \"#RRGGBB\".");

    private static IReadOnlyList<MetricGroup> ParseMetrics(JsonElement metrics)
    {
        var groups = new List<MetricGroup>();
        foreach (var group in metrics.EnumerateArray())
        {
            var values = group.GetProperty("values").EnumerateObject()
                .Select(p => new KeyValuePair<string, string>(p.Name,
                    p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetDouble().ToString("0.###", CultureInfo.InvariantCulture) : p.Value.GetString()!))
                .ToList();
            groups.Add(new MetricGroup(
                group.GetProperty("comment").GetString()!, group.GetProperty("prefix").GetString()!, group.GetProperty("element").GetString()!, values));
        }

        return groups;
    }
}
