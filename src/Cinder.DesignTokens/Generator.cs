namespace Cinder.DesignTokens;

// Everything design-tokens.json produces, as file contents by path relative to src/Cinder.App/Theming.
public static class Generator
{
    public const string TokensFile = "design-tokens.json";

    public static IReadOnlyDictionary<string, string> Generate(TokenFile tokens)
    {
        var files = new Dictionary<string, string> { ["Metrics.xaml"] = XamlMetricsWriter.Write(tokens) };
        foreach (var theme in tokens.Themes)
            files[$"Palettes/{theme.Name}.xaml"] = XamlPaletteWriter.Write(theme, PaletteDeriver.Derive(theme));
        return files;
    }
}
