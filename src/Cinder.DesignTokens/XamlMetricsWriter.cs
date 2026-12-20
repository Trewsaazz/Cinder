using System.Text;

namespace Cinder.DesignTokens;

// Writes Theming/Metrics.xaml: the sizes, corner radii and spacing shared by controls and views.
public static class XamlMetricsWriter
{
    public static string Write(TokenFile tokens)
    {
        var text = new StringBuilder();
        text.Append("<!--\n");
        text.Append("    Metrics (docs/theme.md, section 6): shared sizes, corner radii and spacing.\n");
        text.Append("    GENERATED from Theming/design-tokens.json by eng/generate-tokens.ps1: edit that file, not this one.\n");
        text.Append("    Views use Thickness resources for margins and padding. A window can override a key in its\n");
        text.Append("    own resources, for example a dialog sets Height.Control to 32 so its controls are larger.\n");
        text.Append("-->\n");
        text.Append("<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n");
        text.Append("                    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n");
        text.Append("                    xmlns:sys=\"clr-namespace:System;assembly=System.Runtime\">\n");

        foreach (var group in tokens.Metrics)
        {
            text.Append('\n');
            text.Append($"    <!-- {group.Comment} -->\n");
            var element = group.Element == "Double" ? "sys:Double" : group.Element;
            foreach (var (name, value) in group.Values)
                text.Append($"    <{element} x:Key=\"{group.Prefix}.{name}\">{value}</{element}>\n");
        }

        text.Append("\n</ResourceDictionary>\n");
        return text.ToString();
    }
}
