using System.Text;

namespace Cinder.DesignTokens;

// Writes a theme's palette as the XAML file the app merges (Theming/Palettes/<Name>.xaml).
public static class XamlPaletteWriter
{
    public static string Write(ThemeDefinition theme, Palette palette)
    {
        var kind = theme.IsDark ? "dark" : "light";
        var text = new StringBuilder();
        text.Append("<!--\n");
        text.Append($"    {theme.Name}: the {kind} theme (docs/theme.md, section 4).{(theme.Tagline.Length > 0 ? " " + theme.Tagline : string.Empty)}\n");
        text.Append("    GENERATED from Theming/design-tokens.json by eng/generate-tokens.ps1: edit that file, not this one.\n");
        text.Append("    Every colour the app uses, by role. Views never use colour literals; they use these keys through\n");
        text.Append("    DynamicResource, so ThemeService can swap palettes at runtime. Every palette defines exactly the\n");
        text.Append("    same keys (a test checks this).\n");
        text.Append("-->\n");
        text.Append("<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n");
        text.Append("                    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n");
        text.Append("                    xmlns:sys=\"clr-namespace:System;assembly=System.Runtime\">\n");

        foreach (var section in PaletteLayout.Sections)
        {
            text.Append('\n');
            text.Append($"    <!-- {(theme.IsDark ? section.DarkComment : section.LightComment)} -->\n");
            foreach (var entry in section.Entries)
                Append(text, entry, palette[entry.Key]);
        }

        text.Append("\n</ResourceDictionary>\n");
        return text.ToString();
    }

    private static void Append(StringBuilder text, PaletteLayout.Entry entry, TokenValue value)
    {
        switch (entry.Kind)
        {
            case TokenKind.Brush:
                text.Append($"    <SolidColorBrush x:Key=\"{entry.Key}\" Color=\"{value.Colour}\" />\n");
                break;
            case TokenKind.Colour:
                text.Append($"    <Color x:Key=\"{entry.Key}\">{value.Colour}</Color>\n");
                break;
            case TokenKind.Number:
                text.Append($"    <sys:Double x:Key=\"{entry.Key}\">{value.Text}</sys:Double>\n");
                break;
            case TokenKind.Flag:
                text.Append($"    <sys:Boolean x:Key=\"{entry.Key}\">{value.Text}</sys:Boolean>\n");
                break;
            default:
                text.Append($"    <RadialGradientBrush x:Key=\"{entry.Key}\" Center=\"0.5,0.5\" GradientOrigin=\"0.5,0.5\" RadiusX=\"0.5\" RadiusY=\"0.5\">\n");
                text.Append($"        <GradientStop Color=\"{value.Stops![0]}\" Offset=\"0\" />\n");
                text.Append($"        <GradientStop Color=\"{value.Stops![1]}\" Offset=\"0.55\" />\n");
                text.Append($"        <GradientStop Color=\"{value.Stops![2]}\" Offset=\"1\" />\n");
                text.Append("    </RadialGradientBrush>\n");
                break;
        }
    }
}
