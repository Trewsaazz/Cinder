using System.IO;
using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Tests.Theming;

// The palettes and Metrics.xaml are generated from design-tokens.json (eng/generate-tokens.ps1). These check
// that the committed files are what the JSON says and that the enum, the JSON and the palette files agree.
public class DesignTokensTests
{
    private static string ThemingDirectory => ThemingFiles.Directory;

    private static TokenFile Tokens => TokenFile.Load(ThemingFiles.TokenFile);

    private static string Normalised(string path) => File.ReadAllText(path).Replace("\r\n", "\n");

    [Fact]
    public void TheCommittedFiles_AreWhatTheJsonGenerates()
    {
        foreach (var (relativePath, content) in Generator.Generate(Tokens))
            Assert.True(content == Normalised(Path.Combine(ThemingDirectory, relativePath)),
                $"Theming/{relativePath} is out of date: run eng/generate-tokens.ps1 and commit the result.");
    }

    [Fact]
    public void EveryAppTheme_HasAJsonEntryAPaletteFileADisplayNameAndTheRightKind()
    {
        var themes = Tokens.Themes.ToDictionary(t => t.Name);
        Assert.Equal(Enum.GetNames<AppTheme>().Order(), themes.Keys.Order());

        foreach (var theme in Enum.GetValues<AppTheme>())
        {
            var file = Path.Combine(ThemingDirectory, "Palettes", $"{theme}.xaml");
            Assert.True(File.Exists(file), $"{theme} has no palette file.");
            Assert.Equal(themes[theme.ToString()].IsDark, AppThemes.IsDark(theme));
            Assert.Equal(themes[theme.ToString()].IsDark, XamlPaletteReader.Read(file).IsDark);
        }

        // Every palette file belongs to a theme.
        Assert.Equal(Enum.GetNames<AppTheme>().Order(),
            Directory.GetFiles(Path.Combine(ThemingDirectory, "Palettes"), "*.xaml").Select(Path.GetFileNameWithoutExtension).Order());
    }

    [Fact]
    public void EveryPalette_HasExactlyTheLayoutsKeys()
    {
        var expected = PaletteLayout.Entries.Select(e => e.Key).Order().ToList();
        foreach (var file in Directory.GetFiles(Path.Combine(ThemingDirectory, "Palettes"), "*.xaml"))
            Assert.Equal(expected, XamlPaletteReader.Read(file).Keys.Order().ToList());
    }

    [Theory]
    [InlineData("Brush.Surface.Window", "#101012")]
    [InlineData("Brush.Surface.Panel", "#18181B")]
    [InlineData("Brush.Surface.Input", "#202024")]
    [InlineData("Brush.Surface.Hover", "#242429")]
    [InlineData("Brush.Surface.Overlay", "#27272A")]
    [InlineData("Brush.Border.Subtle", "#2C2C32")]
    [InlineData("Brush.Border.Default", "#2E2E33")]
    [InlineData("Brush.Border.Control", "#6E6E78")]
    [InlineData("Brush.Text.Primary", "#F5F5F6")]
    [InlineData("Brush.Text.Secondary", "#B4B4BC")]
    [InlineData("Brush.Text.Muted", "#9A9AA3")]
    [InlineData("Brush.Accent", "#F7531E")]
    [InlineData("Color.Flame.Start", "#E5162B")]
    [InlineData("Color.Flame.Mid", "#F7531E")]
    [InlineData("Color.Flame.End", "#FFB800")]
    public void ForgePalette_UsesTheSpecifiedColours(string key, string colour) =>
        Assert.Equal(Rgba.Parse(colour), XamlPaletteReader.Read(ThemingFiles.Palette(AppTheme.Forge)).Colour(key));

    [Theory]
    [InlineData("Brush.Surface.Window", "#F2F2F3")]
    [InlineData("Brush.Surface.Panel", "#FFFFFF")]
    [InlineData("Brush.Text.Primary", "#0A0A0B")]
    [InlineData("Brush.Text.Secondary", "#5C5C63")]
    [InlineData("Color.Flame.Start", "#E5162B")]
    [InlineData("Color.Flame.Mid", "#F7531E")]
    [InlineData("Color.Flame.End", "#FFB800")]
    public void IgnitionPalette_UsesTheSpecifiedColours(string key, string colour) =>
        Assert.Equal(Rgba.Parse(colour), XamlPaletteReader.Read(ThemingFiles.Palette(AppTheme.Ignition)).Colour(key));

    [Fact]
    public void TheTokenFile_RejectsWhatItCannotUse()
    {
        const string metrics = "\"metrics\": []";
        const string seeds = "\"seeds\": { \"canvas\": \"#000000\", \"panel\": \"#111111\", \"elevated\": \"#222222\", \"border\": \"#333333\", \"text\": \"#EEEEEE\", \"muted\": \"#999999\", \"accent\": \"#3366FF\" }";

        string Theme(string extra = "", string name = "T", string kind = "dark", string seedsText = seeds) =>
            $"{{ {metrics}, \"themes\": [ {{ \"name\": \"{name}\", \"kind\": \"{kind}\", {seedsText}{extra} }} ] }}";

        Assert.Single(TokenFile.Parse(Theme()).Themes);
        Assert.Throws<FormatException>(() => TokenFile.Parse(Theme(kind: "grey")));
        Assert.Throws<FormatException>(() => TokenFile.Parse(Theme(seedsText: seeds.Replace("\"muted\": \"#999999\", ", string.Empty))));
        Assert.Throws<FormatException>(() => TokenFile.Parse(Theme(", \"overrides\": { \"Brush.No.Such\": \"#FFFFFF\" }")));
        Assert.Throws<FormatException>(() => TokenFile.Parse(Theme(", \"overrides\": { \"Brush.Accent\": \"blue\" }")));
        Assert.Throws<FormatException>(() => TokenFile.Parse(Theme(", \"overrides\": { \"Opacity.Shadow\": \"0.4\" }")));
        Assert.Throws<FormatException>(() => TokenFile.Parse(
            $"{{ {metrics}, \"themes\": [ {{ \"name\": \"T\", \"kind\": \"dark\", {seeds} }}, {{ \"name\": \"t\", \"kind\": \"dark\", {seeds} }} ] }}"));
    }
}

public class ThemeDefaultsTests
{
    [Fact]
    public void ForgeIsTheDefault() => Assert.Equal(AppTheme.Forge, ThemeService.Default);
}
