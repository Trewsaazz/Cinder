using System.IO;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using Cinder.DesignTokens;

namespace Cinder.App.Theming;

// The editable seeds in settings.json. Keep the saved format independent of WPF brushes.
public sealed record CustomThemeColors(bool IsDark, string Canvas, string Panel, string Elevated, string Border,
    string Text, string Muted, string Accent)
{
    public AppTheme? BaseTheme { get; init; }
    public string? Flame { get; init; }
    public CustomStatusColors? Status { get; init; }
    public CustomSyntaxColors? Syntax { get; init; }

    private static readonly Lazy<TokenFile> BuiltIn = new(() =>
    {
        using var source = typeof(CustomThemeColors).Assembly.GetManifestResourceStream("Cinder.DesignTokens.json")!;
        using var reader = new StreamReader(source);
        return TokenFile.Parse(reader.ReadToEnd());
    });
    private static readonly ConcurrentDictionary<AppTheme, Palette> BasePalettes = new();

    internal static CustomThemeColors Starter(AppTheme theme)
    {
        var definition = Definition(theme);
        var seeds = definition.Seeds;
        var isDark = definition.IsDark;
        return new CustomThemeColors(isDark, seeds.Canvas.ToString(), seeds.Panel.ToString(), seeds.Elevated.ToString(),
            seeds.Border.ToString(), seeds.Text.ToString(), seeds.Muted.ToString(), seeds.Accent.ToString()) { BaseTheme = theme };
    }

    private static ThemeDefinition Definition(AppTheme theme) => BuiltIn.Value.Themes.Single(t => t.Name == theme.ToString());

    internal Palette? Derive()
    {
        try
        {
            var seeds = new ThemeSeeds(Parse(Canvas), Parse(Panel), Parse(Elevated), Parse(Border),
                Parse(Text), Parse(Muted), Parse(Accent));
            var overrides = new Dictionary<string, TokenValue>();
            var definition = new ThemeDefinition("Custom", IsDark, "", seeds, overrides);
            if (BaseTheme is { } theme && Enum.IsDefined(theme) && AppThemes.IsDark(theme) == IsDark)
            {
                var starter = Definition(theme);
                if (starter.Seeds == seeds)
                    overrides = new(starter.Overrides);
                else if (starter.Overrides.Count > 0)
                {
                    // Retain hand-tuned tokens until a seed edit affects their derived value.
                    var baseline = BasePalettes.GetOrAdd(theme, _ =>
                        PaletteDeriver.Derive(starter with { Overrides = new Dictionary<string, TokenValue>() }));
                    var draft = PaletteDeriver.Derive(definition);
                    overrides = starter.Overrides.Where(pair => baseline[pair.Key].SameAs(draft[pair.Key]))
                        .ToDictionary(pair => pair.Key, pair => pair.Value);
                }
            }
            if (Flame is not null)
            {
                var flame = Parse(Flame);
                overrides["Color.Flame.Start"] = TokenValue.OfColour(ColorMath.ShiftLightness(flame, -0.15));
                overrides["Color.Flame.Mid"] = TokenValue.OfColour(flame);
                overrides["Color.Flame.End"] = TokenValue.OfColour(ColorMath.ShiftLightness(flame, 0.15));
            }
            if (Status is not null)
            {
                foreach (var (key, hex) in Status.Values())
                    if (hex is not null)
                        overrides[key] = TokenValue.Brush(Parse(hex));
            }
            if (Syntax is not null)
            {
                foreach (var (key, hex) in Syntax.Values())
                    if (hex is not null)
                        overrides[key] = TokenValue.Brush(Parse(hex));
            }
            return PaletteDeriver.Derive(definition with { Overrides = overrides });
        }
        catch (FormatException)
        {
            return null;
        }
    }

    internal static Rgba Parse(string? text)
    {
        var hex = text?.Trim();
        if (hex?.StartsWith('#') == true) hex = hex[1..];
        if (hex?.Length != 6)
            throw new FormatException();
        return Rgba.Parse(hex);
    }
}

public sealed record CustomStatusColors(string? Info = null, string? Success = null,
    string? Warning = null, string? Error = null)
{
    internal IEnumerable<(string Key, string? Hex)> Values() =>
    [
        ("Brush.Status.Info", Info), ("Brush.Status.Success", Success),
        ("Brush.Status.Warning", Warning), ("Brush.Status.Error", Error),
    ];
}

public sealed record CustomSyntaxColors(string? Keyword = null, string? String = null, string? Number = null,
    string? Comment = null, string? Type = null, string? Function = null, string? Parameter = null,
    string? Operator = null, string? Error = null)
{
    internal IEnumerable<(string Key, string? Hex)> Values() =>
    [
        ("Brush.Syntax.Keyword", Keyword), ("Brush.Syntax.String", String), ("Brush.Syntax.Number", Number),
        ("Brush.Syntax.Comment", Comment), ("Brush.Syntax.Type", Type), ("Brush.Syntax.Function", Function),
        ("Brush.Syntax.Parameter", Parameter), ("Brush.Syntax.Operator", Operator), ("Brush.Syntax.Error", Error),
    ];
}

internal static class PaletteResources
{
    internal static ResourceDictionary Create(Palette palette)
    {
        var resources = new ResourceDictionary();
        foreach (var key in palette.Keys)
        {
            var value = palette[key];
            var resource = value.Kind switch
            {
                TokenKind.Brush => (object)Brush(value.Colour),
                TokenKind.Colour => ColorOf(value.Colour),
                TokenKind.Number => value.Number,
                TokenKind.Flag => value.Flag,
                _ => Glow(value.Stops!),
            };
            resources.Add(key, resource);
        }
        resources["Brush.Flame"] = FlameBrush(
            ColorOf(palette.Colour("Color.Flame.Start")),
            ColorOf(palette.Colour("Color.Flame.Mid")),
            ColorOf(palette.Colour("Color.Flame.End")));
        return resources;
    }

    internal static LinearGradientBrush FlameBrush(Color start, Color mid, Color end)
    {
        var brush = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(start, 0),
                new(mid, 0.5),
                new(end, 1),
            },
            new Point(0, 0),
            new Point(1, 0));
        brush.Freeze();
        return brush;
    }

    internal static SolidColorBrush Brush(Rgba value)
    {
        var brush = new SolidColorBrush(ColorOf(value));
        brush.Freeze();
        return brush;
    }

    private static Color ColorOf(Rgba value) => Color.FromArgb(value.A, value.R, value.G, value.B);

    private static RadialGradientBrush Glow(IReadOnlyList<Rgba> stops)
    {
        var brush = new RadialGradientBrush(new GradientStopCollection
        {
            new(ColorOf(stops[0]), 0),
            new(ColorOf(stops[1]), 0.55),
            new(ColorOf(stops[2]), 1),
        });
        brush.Freeze();
        return brush;
    }
}
