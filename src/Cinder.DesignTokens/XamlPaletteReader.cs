using System.Globalization;
using System.Xml.Linq;

namespace Cinder.DesignTokens;

// Reads a palette XAML file (the generated ones, or the hand-written ones they replaced) into a Palette.
public static class XamlPaletteReader
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static Palette Read(string path) => Parse(XDocument.Load(path));

    public static Palette Parse(XDocument document)
    {
        var palette = new Palette();
        foreach (var element in document.Root!.Elements())
        {
            var key = element.Attribute(X + "Key")?.Value;
            if (key is null)
                continue;

            palette[key] = element.Name.LocalName switch
            {
                "SolidColorBrush" => TokenValue.Brush(Rgba.Parse(element.Attribute("Color")!.Value)),
                "Color" => TokenValue.OfColour(Rgba.Parse(element.Value)),
                "Double" => TokenValue.OfNumber(double.Parse(element.Value, CultureInfo.InvariantCulture)),
                "Boolean" => TokenValue.OfFlag(bool.Parse(element.Value)),
                "RadialGradientBrush" => Glow(element),
                var other => throw new FormatException($"{key}: unexpected element <{other}>."),
            };
        }

        return palette;
    }

    private static TokenValue Glow(XElement element)
    {
        var stops = element.Elements().Where(e => e.Name.LocalName == "GradientStop")
            .Select(e => Rgba.Parse(e.Attribute("Color")!.Value)).ToList();
        return stops.Count == 3
            ? TokenValue.OfGlow(stops[0], stops[1], stops[2])
            : throw new FormatException("The glow needs three gradient stops.");
    }
}
