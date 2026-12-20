namespace Cinder.DesignTokens;

public sealed record ContrastFailure(string Theme, string Rule, string Foreground, string Background, double Ratio, double Required)
{
    // A contrast ratio reads "4.1:1"; a distance (below 1) reads "0.034" with its minimum.
    public override string ToString() => Required < 1
        ? $"{Theme}: {Foreground} and {Background} are {Ratio:0.000} apart, {Rule} needs {Required:0.000}"
        : $"{Theme}: {Foreground} on {Background} is {Ratio:0.00}:1, {Rule} needs {Required:0.0}";
}

// What every palette must satisfy (WCAG 2.x AA), so a new theme is checked by the same rules as Merlot and
// Linen. A failing pair names the theme, the colours and the ratio.
public static class ContrastRules
{
    // Text must reach 4.5:1 and marks and outlines 3:1 (WCAG 1.4.3 and 1.4.11).
    public const double Text = PaletteDeriver.TextTarget;
    public const double Mark = PaletteDeriver.MarkTarget;

    // A disabled control is exempt from WCAG, but still has to be readable: the primary text at the 0.45
    // opacity the templates use must keep at least this contrast on a panel. Calibrated on Merlot and Linen.
    public const double Disabled = 2.5;

    // Colours that are meant to tell things apart must be at least this far apart in OKLab: any two SQL
    // syntax roles, and the accent against each status colour.
    public const double SyntaxDistance = 0.04;
    public const double AccentStatusDistance = 0.08;

    // Tone separation: a surface has to read as a different surface from the one it sits on, in OKLab lightness.
    // Without it a palette can pass every contrast rule and still draw its islands, hover rows, separators,
    // inputs and menus invisibly (known-bugs #11). Calibrated on the palettes that look right: the lowest
    // values among them are Merlot's and Amethyst's islands (0.030), Nord's hover (0.043), Ember's separator
    // (0.054) and Amethyst's and Ember's input surface (0.019).
    public const double IslandsApart = 0.03;
    public const double HoverApart = 0.04;
    public const double SeparatorApart = 0.05;
    public const double SurfaceApart = 0.015;

    private static readonly string[] TextSurfaces =
        ["Brush.Surface.Window", "Brush.Surface.Panel", "Brush.Surface.Sunken", "Brush.Surface.Input", "Brush.Surface.Overlay", "Brush.Surface.Hover"];

    private static readonly string[] Syntax =
    [
        "Brush.Syntax.Keyword", "Brush.Syntax.String", "Brush.Syntax.Number", "Brush.Syntax.Comment", "Brush.Syntax.Type",
        "Brush.Syntax.Function", "Brush.Syntax.Parameter", "Brush.Syntax.Operator", "Brush.Syntax.Error",
    ];

    public static IEnumerable<ContrastFailure> Check(string theme, Palette palette)
    {
        var failures = new List<ContrastFailure>();

        void Pair(string rule, string foreground, string background, double required)
        {
            var ratio = ColorMath.Contrast(palette.Colour(foreground), palette.Colour(background));
            if (ratio < required)
                failures.Add(new ContrastFailure(theme, rule, foreground, background, ratio, required));
        }

        void OnAll(string rule, string foreground, IEnumerable<string> backgrounds, double required)
        {
            foreach (var background in backgrounds)
                Pair(rule, foreground, background, required);
        }

        foreach (var text in new[] { "Brush.Text.Primary", "Brush.Text.Secondary", "Brush.Text.Muted", "Brush.Accent.Text", "Brush.Link", "Brush.Link.Hover" })
            OnAll("text", text, TextSurfaces, Text);

        OnAll("text", "Brush.Text.Primary", ["Brush.Surface.Selection", "Brush.Row.Modified", "Brush.Row.Added", "Brush.Row.Deleted"], Text);
        Pair("text", "Brush.Row.DeletedText", "Brush.Row.Deleted", Text);
        OnAll("text", "Brush.Text.OnAccent", ["Brush.Accent", "Brush.Accent.Hover", "Brush.Accent.Pressed"], Text);
        Pair("text", "Brush.Text.OnError", "Brush.Status.Error", Text);
        OnAll("text", "Brush.Window.CloseText", ["Brush.Window.CloseHover", "Brush.Window.ClosePressed"], Text);
        Pair("text", "Brush.Tooltip.Text", "Brush.Tooltip.Background", Text);

        foreach (var status in new[] { "Brush.Status.Success", "Brush.Status.Warning", "Brush.Status.Error", "Brush.Status.Info" })
            OnAll("text", status, ["Brush.Surface.Panel", "Brush.Surface.Overlay"], Text);

        foreach (var syntax in Syntax)
            OnAll("text", syntax, ["Brush.Surface.Panel", "Brush.Editor.CurrentLine", "Brush.Debug.CurrentStatement", "Brush.Debug.CallerStatement"], Text);

        OnAll("a mark", "Brush.Border.Control", ["Brush.Surface.Panel", "Brush.Surface.Sunken", "Brush.Surface.Input"], Mark);
        OnAll("a mark", "Brush.Border.Focus", ["Brush.Surface.Window", "Brush.Surface.Panel", "Brush.Surface.Overlay"], Mark);
        OnAll("a mark", "Brush.Accent.Indicator", ["Brush.Surface.Window", "Brush.Surface.Panel", "Brush.Surface.Sunken", "Brush.Surface.Overlay"], Mark);
        foreach (var kind in new[] { "Table", "View", "Routine", "Trigger", "Generator" })
            Pair("a mark", $"Brush.Object.{kind}", "Brush.Surface.Panel", Mark);

        var panel = palette.Colour("Brush.Surface.Panel");

        // The islands are the lighter step over the canvas (docs/theme.md, section 4).
        var islands = ColorMath.Lightness(panel) - ColorMath.Lightness(palette.Colour("Brush.Surface.Window"));
        if (islands < IslandsApart)
            failures.Add(new ContrastFailure(theme, "islands lighter than the canvas (OKLab lightness)", "Brush.Surface.Panel", "Brush.Surface.Window", islands, IslandsApart));

        void Apart(string rule, string surface, double required)
        {
            var distance = Math.Abs(ColorMath.Lightness(palette.Colour(surface)) - ColorMath.Lightness(panel));
            if (distance < required)
                failures.Add(new ContrastFailure(theme, rule, surface, "Brush.Surface.Panel", distance, required));
        }

        Apart("hover visible on a panel (OKLab lightness)", "Brush.Surface.Hover", HoverApart);
        Apart("separators visible on a panel (OKLab lightness)", "Brush.Border.Subtle", SeparatorApart);
        Apart("inputs visible on a panel (OKLab lightness)", "Brush.Surface.Sunken", SurfaceApart);
        Apart("filled inputs visible on a panel (OKLab lightness)", "Brush.Surface.Input", SurfaceApart);
        Apart("menus visible on a panel (OKLab lightness)", "Brush.Surface.Overlay", SurfaceApart);

        var disabled = ColorMath.Contrast(ColorMath.WithAlpha(palette.Colour("Brush.Text.Primary"), 0.45), panel);
        if (disabled < Disabled)
            failures.Add(new ContrastFailure(theme, "a disabled control", "Brush.Text.Primary at 45 %", "Brush.Surface.Panel", disabled, Disabled));

        for (var i = 0; i < Syntax.Length; i++)
        {
            for (var j = i + 1; j < Syntax.Length; j++)
            {
                var distance = ColorMath.Distance(palette.Colour(Syntax[i]), palette.Colour(Syntax[j]));
                if (distance < SyntaxDistance)
                    failures.Add(new ContrastFailure(theme, "syntax roles apart (OKLab distance)", Syntax[i], Syntax[j], distance, SyntaxDistance));
            }
        }

        foreach (var status in new[] { "Brush.Status.Success", "Brush.Status.Warning", "Brush.Status.Error", "Brush.Status.Info" })
        {
            var distance = ColorMath.Distance(palette.Colour("Brush.Accent"), palette.Colour(status));
            if (distance < AccentStatusDistance)
                failures.Add(new ContrastFailure(theme, "accent apart from status (OKLab distance)", "Brush.Accent", status, distance, AccentStatusDistance));
        }

        return failures;
    }
}
