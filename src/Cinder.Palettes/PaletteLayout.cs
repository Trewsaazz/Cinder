namespace Cinder.DesignTokens;

// The keys of a palette file, in the order and groups they are written in, with the comment above each
// group. The single list every palette is checked against: a theme that lacks a key, or has an unknown one,
// is an error.
public static class PaletteLayout
{
    public const string IsDark = "Theme.IsDark";

    public sealed record Entry(string Key, TokenKind Kind);

    public sealed record Section(string DarkComment, string LightComment, IReadOnlyList<Entry> Entries);

    private static Entry B(string key) => new(key, TokenKind.Brush);

    private static Section S(string comment, params Entry[] entries) => new(comment, comment, entries);

    public static IReadOnlyList<Section> Sections { get; } =
    [
        new("Surfaces, darkest (canvas) to lightest (floating)", "Surfaces: the canvas is the darker tone, islands lighter; pure white only for inputs and floating surfaces",
        [
            B("Brush.Surface.Window"), B("Brush.Surface.Sunken"), B("Brush.Surface.Panel"), B("Brush.Surface.Input"), B("Brush.Surface.Overlay"),
            B("Brush.Surface.Hover"), B("Brush.Surface.Pressed"), B("Brush.Surface.Selection"), B("Brush.Overlay.Scrim"),
        ]),
        S("Borders", B("Brush.Border.Subtle"), B("Brush.Border.Default"), B("Brush.Border.Control"), B("Brush.Border.Focus")),
        S("The outer ring around a focused input: the accent at 35 %.", B("Brush.Focus.Ring")),
        S("Text. OnAccent is the foreground on an accent fill and OnError the one on an error fill: each theme's darkest\n         tone or white, whichever reads better (WCAG AA).",
            B("Brush.Text.Primary"), B("Brush.Text.Secondary"), B("Brush.Text.Muted"), B("Brush.Text.OnAccent"), B("Brush.Text.OnError"),
            B("Brush.Link"), B("Brush.Link.Hover")),
        S("Accent: the theme's own colour as a fill (Accent, with Hover and Pressed), as text (Accent.Text) and as a thin mark\n         such as a tab line, a focus border or a progress bar (Accent.Indicator: the accent itself when it is visible enough\n         on the surfaces, else its nearest shade that is).",
            B("Brush.Accent"), B("Brush.Accent.Hover"), B("Brush.Accent.Pressed"), B("Brush.Accent.Text"), B("Brush.Accent.Indicator")),
        S("Flame gradient stops for the activity line and launcher.",
            new Entry("Color.Flame.Start", TokenKind.Colour), new Entry("Color.Flame.Mid", TokenKind.Colour), new Entry("Color.Flame.End", TokenKind.Colour)),
        S("Status", B("Brush.Status.Success"), B("Brush.Status.Warning"), B("Brush.Status.Error"), B("Brush.Status.Info"), B("Brush.Status.Neutral")),
        S("Data grid", B("Brush.Grid.Line"), B("Brush.Grid.RowAlternate")),
        S("Staged row edits in the data grid", B("Brush.Row.Modified"), B("Brush.Row.Added"), B("Brush.Row.Deleted"), B("Brush.Row.DeletedText")),
        S("Object types in the explorer: muted tints, never red or burgundy (reserved for errors and\n         the brand). Other types use Text.Secondary.",
            B("Brush.Object.Table"), B("Brush.Object.View"), B("Brush.Object.Routine"), B("Brush.Object.Trigger"), B("Brush.Object.Generator")),
        S("SQL syntax (docs/theme.md, section 4), on Surface.Panel. Identifiers use Text.Primary.",
            B("Brush.Syntax.Keyword"), B("Brush.Syntax.String"), B("Brush.Syntax.Number"), B("Brush.Syntax.Comment"), B("Brush.Syntax.Type"),
            B("Brush.Syntax.Function"), B("Brush.Syntax.Parameter"), B("Brush.Syntax.Operator"), B("Brush.Syntax.Error")),
        S("SQL editor chrome (docs/theme.md, section 11): the caret's line, the bracket pair at the\n         caret, indent guides, search matches (amber, apart from the selection).",
            B("Brush.Editor.CurrentLine"), B("Brush.Editor.BracketMatch"), B("Brush.Editor.IndentGuide"), B("Brush.Editor.SearchMatch")),
        S("Debugger (docs/theme.md, section 11): the statement a debug run is paused at, and the statements of the callers waiting for it.\n         Both are a faint wash of the accent over the panel; the arrow in the gutter is Accent.Indicator.",
            B("Brush.Debug.CurrentStatement"), B("Brush.Debug.CallerStatement")),
        S("Tooltips are inverted against the theme.", B("Brush.Tooltip.Background"), B("Brush.Tooltip.Text")),
        S("Scrollbar thumb: muted text at 40 %, 70 % on hover.", B("Brush.Scrollbar.Thumb"), B("Brush.Scrollbar.ThumbHover")),
        new("Shadow of floating elements. On dark, elevation is mostly shown by a lighter surface.",
            "Shadow of floating elements: soft, tinted with the text colour, never pure black.",
            [new Entry("Color.Shadow", TokenKind.Colour), new Entry("Opacity.Shadow", TokenKind.Number)]),
        S("The window's Close button: Windows' own red, with white text, the same in every theme.",
            B("Brush.Window.CloseHover"), B("Brush.Window.ClosePressed"), B("Brush.Window.CloseText")),
        S("Docking (panels, tabs, captions), applied to AvalonDock by DockTheme",
            B("Brush.Dock.Background"), B("Brush.Dock.Border"), B("Brush.Dock.Text"), B("Brush.Dock.TextSecondary"), B("Brush.Dock.TextMuted"),
            B("Brush.Dock.TabSelected"), B("Brush.Dock.TabSelectedText"), B("Brush.Dock.TabInactive")),
        S("Where a dragged panel will land: the accent at 16 %.", B("Brush.Dock.DropZone")),
        S("Welcome page hero glow: the single faint radial gradient allowed by docs/theme.md, in the theme's accent.",
            new Entry("Brush.Welcome.Glow", TokenKind.Glow)),
        S("Whether the theme is dark: picks the base AvalonDock theme and groups the Preferences picker.",
            new Entry(IsDark, TokenKind.Flag)),
    ];

    public static IEnumerable<Entry> Entries => Sections.SelectMany(s => s.Entries);

    public static IReadOnlyDictionary<string, TokenKind> Kinds { get; } = Entries.ToDictionary(e => e.Key, e => e.Kind);
}
