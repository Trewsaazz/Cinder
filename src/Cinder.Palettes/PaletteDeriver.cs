namespace Cinder.DesignTokens;

// Builds a theme's whole palette from its seven seed colours. Every key has a rule, written in terms of
// other keys; a theme's overrides replace a key's rule, and the keys that use it see the override (the
// rules are resolved lazily). The rules are documented in docs/theme.md, section 4.
//
// The accent is never changed. What changes around it is the foreground on an accent fill (white or the
// theme's darkest tone, whichever reads better), and, where the accent is used as thin text or marks and
// would be too faint on the surfaces, a shade of the same hue (Accent.Text, Link, Accent.Indicator).
public static class PaletteDeriver
{
    public static Palette Derive(ThemeDefinition theme)
    {
        var resolver = new Resolver(theme);
        var palette = new Palette();
        foreach (var entry in PaletteLayout.Entries)
            palette[entry.Key] = resolver.Get(entry.Key);
        return palette;
    }

    // WCAG AA: 4.5:1 for text, 3:1 for marks and outlines.
    public const double TextTarget = 4.5;
    public const double MarkTarget = 3.0;

    private static readonly Rgba Amber = Rgba.Parse("#E3AE3B");
    private static readonly Rgba Green = Rgba.Parse("#4CC38A");
    private static readonly Rgba Coral = Rgba.Parse("#FF6B57");

    private sealed class Resolver(ThemeDefinition theme)
    {
        private readonly Dictionary<string, TokenValue> _cache = new();
        private readonly HashSet<string> _resolving = [];
        private ThemeSeeds Seeds => theme.Seeds;
        private bool Dark => theme.IsDark;

        public TokenValue Get(string key)
        {
            if (_cache.TryGetValue(key, out var cached))
                return cached;
            if (!_resolving.Add(key))
                throw new InvalidOperationException($"The rule for {key} depends on itself.");

            var value = theme.Overrides.TryGetValue(key, out var overridden) ? overridden : Rule(key);
            _resolving.Remove(key);
            _cache[key] = value;
            return value;
        }

        private Rgba C(string key) => Get(key).Colour;

        // The accent washed over the panel for a statement of a paused run: the share asked for, or less where a syntax
        // colour (Comment, often) would stop reading on it at 4.5:1.
        private Rgba StatementWash(double wanted)
        {
            var panel = C("Brush.Surface.Panel");
            var accent = C("Brush.Accent.Indicator");
            var texts = SyntaxKeys.Select(C).Append(C("Brush.Text.Primary")).ToList();
            for (var share = wanted; share > 0; share -= 0.005)
            {
                var wash = ColorMath.Mix(panel, accent, share);
                if (texts.All(text => ColorMath.Contrast(text, wash) >= TextTarget))
                    return wash;
            }
            return panel;
        }

        private static readonly string[] SyntaxKeys =
        [
            "Brush.Syntax.Keyword", "Brush.Syntax.String", "Brush.Syntax.Number", "Brush.Syntax.Comment", "Brush.Syntax.Type",
            "Brush.Syntax.Function", "Brush.Syntax.Parameter", "Brush.Syntax.Operator", "Brush.Syntax.Error",
        ];

        private static TokenValue B(Rgba colour) => TokenValue.Brush(colour);

        private Rgba Pick(Rgba against, Rgba a, Rgba b) => ColorMath.Contrast(a, against) >= ColorMath.Contrast(b, against) ? a : b;

        // The surfaces a text colour has to be readable on, and the ones a mark has to be visible on.
        private IReadOnlyList<Rgba> TextSurfaces => new[]
            { "Brush.Surface.Window", "Brush.Surface.Panel", "Brush.Surface.Sunken", "Brush.Surface.Input", "Brush.Surface.Overlay", "Brush.Surface.Hover" }
            .Select(C).ToList();

        private IReadOnlyList<Rgba> MarkSurfaces => new[]
            { "Brush.Surface.Window", "Brush.Surface.Panel", "Brush.Surface.Sunken", "Brush.Surface.Overlay" }
            .Select(C).ToList();

        // The darkest tone of the theme, for text on a light fill.
        private Rgba Darkest => Dark ? C("Brush.Surface.Window") : C("Brush.Text.Primary");

        private Rgba Foreground(Rgba fill) => Pick(fill, Rgba.White, Darkest);

        // The accent moved in lightness by `delta` (hover lighter, pressed darker), as far as its foreground
        // stays readable on it: the step shrinks until it does.
        // The accent shifted in lightness by delta, or by as much of it as keeps the foreground at the text
        // target (a pastel accent with dark text has little room to get darker). Found by bisection, so the
        // state is as visible as the rule allows.
        private static Rgba State(Rgba accent, double delta, Rgba foreground)
        {
            var full = ColorMath.ShiftLightness(accent, delta);
            if (ColorMath.Contrast(foreground, full) >= TextTarget)
                return full;

            double low = 0, high = 1;
            for (var i = 0; i < 12; i++)
            {
                var middle = (low + high) / 2;
                if (ColorMath.Contrast(foreground, ColorMath.ShiftLightness(accent, delta * middle)) >= TextTarget)
                    low = middle;
                else
                    high = middle;
            }

            return ColorMath.ShiftLightness(accent, delta * low);
        }

        // Pressed is darker than the accent. When the foreground leaves too little room for that to show (a gold
        // with dark text is already near 4.5:1), it is lit instead, twice as far as hover goes, so pressing
        // still changes the button.
        private static Rgba Pressed(Rgba accent, Rgba foreground)
        {
            var darker = State(accent, -0.04, foreground);
            return ColorMath.Distance(accent, darker) >= 0.012
                ? darker
                : ColorMath.ShiftLightness(accent, 0.07);
        }

        private TokenValue Rule(string key)
        {
            switch (key)
            {
                // Surfaces
                case "Brush.Surface.Window": return B(Seeds.Canvas);
                case "Brush.Surface.Panel": return B(Seeds.Panel);
                case "Brush.Surface.Overlay": return B(Dark ? Seeds.Elevated : Rgba.White);
                case "Brush.Surface.Sunken": return B(Dark ? ColorMath.Mix(C("Brush.Surface.Window"), C("Brush.Surface.Panel"), 0.4) : Rgba.White);
                case "Brush.Surface.Input": return B(C("Brush.Surface.Sunken"));
                case "Brush.Surface.Hover": return B(Dark ? ColorMath.Mix(C("Brush.Surface.Panel"), Seeds.Text, 0.07) : Seeds.Elevated);
                case "Brush.Surface.Pressed":
                    return B(Dark ? ColorMath.Mix(C("Brush.Surface.Panel"), Seeds.Text, 0.11) : ColorMath.Mix(C("Brush.Surface.Hover"), Seeds.Text, 0.08));
                case "Brush.Surface.Selection": return B(ColorMath.Mix(C("Brush.Surface.Panel"), C("Brush.Accent"), Dark ? 0.18 : 0.2));
                case "Brush.Overlay.Scrim": return B(Dark ? Rgba.Parse("#80000000") : ColorMath.WithAlpha(Seeds.Text, 0.3));

                // Borders
                case "Brush.Border.Default": return B(Seeds.Border);
                case "Brush.Border.Subtle": return B(ColorMath.Mix(C("Brush.Surface.Panel"), C("Brush.Border.Default"), 0.55));
                case "Brush.Border.Control":
                    return B(ColorMath.Settle(Seeds.Muted, [C("Brush.Surface.Panel"), C("Brush.Surface.Sunken"), C("Brush.Surface.Input")], MarkTarget, backgroundsAreDark: Dark));
                case "Brush.Border.Focus": return B(C("Brush.Accent.Indicator"));
                case "Brush.Focus.Ring": return B(ColorMath.WithAlpha(C("Brush.Accent.Indicator"), 0.35));

                // Text
                case "Brush.Text.Primary": return B(Seeds.Text);
                case "Brush.Text.Muted": return B(Seeds.Muted);
                case "Brush.Text.Secondary": return B(ColorMath.Mix(C("Brush.Text.Primary"), C("Brush.Text.Muted"), 0.45));
                case "Brush.Text.OnAccent": return B(Foreground(C("Brush.Accent")));
                case "Brush.Text.OnError": return B(Foreground(C("Brush.Status.Error")));
                case "Brush.Link": return B(C("Brush.Accent.Text"));
                case "Brush.Link.Hover":
                    return B(ColorMath.Reach(ColorMath.ShiftLightness(C("Brush.Link"), Dark ? 0.06 : -0.06), TextSurfaces, TextTarget, lighter: Dark));

                // Accent
                case "Brush.Accent": return B(Seeds.Accent);
                case "Brush.Accent.Hover": return B(State(C("Brush.Accent"), 0.035, C("Brush.Text.OnAccent")));
                case "Brush.Accent.Pressed": return B(Pressed(C("Brush.Accent"), C("Brush.Text.OnAccent")));
                case "Brush.Accent.Text": return B(ColorMath.Reach(C("Brush.Accent"), TextSurfaces, TextTarget, lighter: Dark));
                case "Brush.Accent.Indicator": return B(ColorMath.Reach(C("Brush.Accent"), MarkSurfaces, MarkTarget, lighter: Dark));

                // Flame gradient: a shade before the accent, then the accent lifted toward amber.
                case "Color.Flame.Start": return TokenValue.OfColour(ColorMath.ShiftLightness(C("Brush.Accent"), -0.15));
                case "Color.Flame.Mid": return TokenValue.OfColour(C("Brush.Accent"));
                case "Color.Flame.End": return TokenValue.OfColour(ColorMath.Mix(C("Brush.Accent"), Amber, 0.55));

                // Status: the same hues in every theme of a kind, so a status never means two things.
                case "Brush.Status.Success": return B(Dark ? Green : Rgba.Parse("#1A6E45"));
                case "Brush.Status.Warning": return B(Dark ? Amber : Rgba.Parse("#855800"));
                case "Brush.Status.Error": return B(Dark ? Coral : Rgba.Parse("#B5341E"));
                case "Brush.Status.Info": return B(Dark ? Rgba.Parse("#7AA7F5") : Rgba.Parse("#2A57B8"));
                case "Brush.Status.Neutral": return B(Seeds.Muted);

                // Data grid and staged edits
                case "Brush.Grid.Line": return B(C("Brush.Border.Subtle"));
                case "Brush.Grid.RowAlternate": return B(ColorMath.Mix(C("Brush.Surface.Panel"), Seeds.Text, 0.03));
                case "Brush.Row.Modified": return B(ColorMath.Mix(C("Brush.Surface.Panel"), Amber, Dark ? 0.12 : 0.2));
                case "Brush.Row.Added": return B(ColorMath.Mix(C("Brush.Surface.Panel"), Green, Dark ? 0.12 : 0.2));
                case "Brush.Row.Deleted": return B(ColorMath.Mix(C("Brush.Surface.Panel"), Coral, Dark ? 0.14 : 0.2));
                case "Brush.Row.DeletedText": return B(ColorMath.Mix(Seeds.Text, C("Brush.Surface.Panel"), Dark ? 0.3 : 0.3));

                // Explorer object types
                case "Brush.Object.Table": return B(Rgba.Parse(Dark ? "#8DAED8" : "#3E6596"));
                case "Brush.Object.View": return B(Rgba.Parse(Dark ? "#8CC7A4" : "#2F7650"));
                case "Brush.Object.Routine": return B(Rgba.Parse(Dark ? "#B7A2E8" : "#6A4FB8"));
                case "Brush.Object.Trigger": return B(Rgba.Parse(Dark ? "#E3B862" : "#8A5D00"));
                case "Brush.Object.Generator": return B(Rgba.Parse(Dark ? "#9FB3BF" : "#506570"));

                // SQL syntax: the keyword is the theme's accent, the rest a fixed set for the kind.
                case "Brush.Syntax.Keyword": return B(C("Brush.Accent.Text"));
                case "Brush.Syntax.String": return B(Rgba.Parse(Dark ? "#9FD3A8" : "#2D7044"));
                case "Brush.Syntax.Number": return B(Rgba.Parse(Dark ? "#F2B482" : "#9A4A12"));
                case "Brush.Syntax.Comment": return B(ColorMath.Mix(Seeds.Muted, C("Brush.Surface.Panel"), Dark ? 0.1 : 0.0));
                case "Brush.Syntax.Type": return B(Rgba.Parse(Dark ? "#B5A3F0" : "#5B3FB0"));
                case "Brush.Syntax.Function": return B(Rgba.Parse(Dark ? "#8CC2F5" : "#1F5AA8"));
                case "Brush.Syntax.Parameter": return B(Rgba.Parse(Dark ? "#7DD3C8" : "#0F6E68"));
                case "Brush.Syntax.Operator": return B(C("Brush.Text.Secondary"));
                case "Brush.Syntax.Error": return B(C("Brush.Status.Error"));

                // Editor chrome
                case "Brush.Editor.CurrentLine": return B(ColorMath.Mix(C("Brush.Surface.Panel"), Seeds.Text, 0.03));
                case "Brush.Editor.BracketMatch": return B(ColorMath.WithAlpha(Seeds.Muted, 0.3));
                case "Brush.Editor.IndentGuide": return B(C("Brush.Border.Subtle"));
                case "Brush.Editor.SearchMatch": return B(ColorMath.WithAlpha(Amber, Dark ? 0.35 : 0.4));

                // Debugger: the paused statement and the statements of the callers waiting for it
                case "Brush.Debug.CurrentStatement": return B(StatementWash(0.14));
                case "Brush.Debug.CallerStatement": return B(StatementWash(0.07));

                // Tooltips: Surface.Overlay with Primary text in dark themes; dark fill with light text in light themes.
                case "Brush.Tooltip.Background": return B(Dark ? C("Brush.Surface.Overlay") : ColorMath.Mix(Seeds.Text, C("Brush.Surface.Panel"), 0.05));
                case "Brush.Tooltip.Text": return B(Dark ? C("Brush.Text.Primary") : C("Brush.Surface.Panel"));

                case "Brush.Scrollbar.Thumb": return B(ColorMath.WithAlpha(Seeds.Muted, 0.4));
                case "Brush.Scrollbar.ThumbHover": return B(ColorMath.WithAlpha(Seeds.Muted, 0.7));

                case "Color.Shadow": return TokenValue.OfColour(Dark ? Rgba.Black : Seeds.Text);
                case "Opacity.Shadow": return TokenValue.OfNumber(Dark ? 0.4 : 0.12);

                // The Close button is Windows' own red with white text in every theme.
                case "Brush.Window.CloseHover": return B(Rgba.Parse("#C42B1C"));
                case "Brush.Window.ClosePressed": return B(Rgba.Parse("#A32518"));
                case "Brush.Window.CloseText": return B(Rgba.White);

                // Docking
                case "Brush.Dock.Background": return B(C("Brush.Surface.Window"));
                case "Brush.Dock.Border": return B(Rgba.Parse("#00000000"));
                case "Brush.Dock.Text": return B(C("Brush.Text.Primary"));
                case "Brush.Dock.TextSecondary": return B(C("Brush.Text.Secondary"));
                case "Brush.Dock.TextMuted": return B(C("Brush.Text.Muted"));
                case "Brush.Dock.TabSelected": return B(C("Brush.Surface.Panel"));
                case "Brush.Dock.TabSelectedText": return B(C("Brush.Text.Primary"));
                case "Brush.Dock.TabInactive": return B(Rgba.Parse("#00000000"));
                case "Brush.Dock.DropZone": return B(ColorMath.WithAlpha(C("Brush.Accent"), 0.16));

                case "Brush.Welcome.Glow":
                {
                    var accent = C("Brush.Accent");
                    return TokenValue.OfGlow(
                        accent with { A = (byte)(Dark ? 0x28 : 0x1C) },
                        accent with { A = (byte)(Dark ? 0x0F : 0x08) },
                        C("Brush.Surface.Window") with { A = 0 });
                }

                case PaletteLayout.IsDark: return TokenValue.OfFlag(Dark);
            }

            throw new InvalidOperationException($"There is no rule for {key}.");
        }
    }
}
