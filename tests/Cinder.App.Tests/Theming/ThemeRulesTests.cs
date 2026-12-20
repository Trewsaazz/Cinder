using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Xml;
using System.Xml.Linq;

namespace Cinder.App.Tests.Theming;

// Keeps the look in one place. Views and code outside src/Cinder.App/Theming must take colours and
// fonts from the theme, so the visual redesign (and light/dark switching) reaches every screen.
// These read the source files, so a rule broken anywhere fails here with the file and line.
public partial class ThemeRulesTests
{
    private static readonly string AppDirectory = Path.Combine(FindRepositoryRoot(), "src", "Cinder.App");
    private static readonly string ThemeDirectory = Path.Combine(AppDirectory, "Theming");

    // Properties that take a colour: Foreground, Background, BorderBrush, Fill, Stroke, Color and
    // anything ending in Brush (VerticalGridLinesBrush, CaretBrush, ...).
    private static bool IsColourProperty(string name) =>
        Last(name) is var n && (n.EndsWith("Foreground") || n.EndsWith("Background") || n.EndsWith("Brush")
            || n is "Fill" or "Stroke" or "Color");

    private static bool IsFontProperty(string name) => Last(name) is "FontFamily" or "FontSize" or "FontWeight";

    // "TextElement.Foreground" -> "Foreground".
    private static string Last(string name) => name[(name.LastIndexOf('.') + 1)..];

    private static bool IsMarkupExtension(string value) => value.TrimStart().StartsWith('{');

    [Fact]
    public void Views_UseNoColourLiterals() =>
        AssertNoViolations(PropertyLiterals(IsColourProperty));

    [Fact]
    public void Views_UseNoFontLiterals() =>
        AssertNoViolations(PropertyLiterals(IsFontProperty));

    [Fact]
    public void Views_UseSpacingResources()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            where IsUnder(file, "Features") || IsUnder(file, "Shell") || Relative(file) == "MainWindow.xaml"
            from element in Load(file).Descendants()
            from violation in SpacingLiterals(element)
            select $"{Relative(file)}({Line(element)}): {violation}";

        AssertNoViolations(violations);
    }

    [Theory]
    [InlineData("<Border Margin=\"4\" />", true)]
    [InlineData("<Border Padding=\"0\" />", false)]
    [InlineData("<Border Margin=\"{DynamicResource Gap.Left.1}\" />", false)]
    [InlineData("<Setter Property=\"Control.Padding\" Value=\"8,4\" />", true)]
    [InlineData("<Setter Property=\"Padding\" Value=\"{DynamicResource Padding.Input}\" />", false)]
    [InlineData("<Border.Margin>0,4</Border.Margin>", true)]
    [InlineData("<Border.Margin><Thickness>4</Thickness></Border.Margin>", true)]
    [InlineData("<Border.Margin><DynamicResource ResourceKey=\"Gap.Left.1\" /></Border.Margin>", false)]
    [InlineData("<Setter Property=\"Padding\"><Setter.Value><Thickness>4</Thickness></Setter.Value></Setter>", true)]
    public void SpacingRule_RecognizesLiteralValues(string xaml, bool expected) =>
        Assert.Equal(expected, SpacingLiterals(XElement.Parse(xaml)).Any());

    [Fact]
    public void Code_UsesNoColourOrFontLiterals()
    {
        var violations =
            from file in SourceFiles("*.cs")
            from line in File.ReadLines(file).Select((text, index) => (text, number: index + 1))
            where CodeLiteral().IsMatch(line.text) && !line.text.TrimStart().StartsWith("//")
            select $"{Relative(file)}({line.number}): {line.text.Trim()}";

        AssertNoViolations(violations);
    }

    // DynamicResource never fails: a mistyped key just leaves the default look. This catches it.
    [Fact]
    public void Views_UseOnlyResourceKeysThatExist()
    {
        var themeKeys = SourceFiles("*.xaml", includeTheme: true)
            .Where(file => file.StartsWith(ThemeDirectory, StringComparison.OrdinalIgnoreCase))
            .SelectMany(KeysDefinedIn)
            .ToHashSet();

        var violations =
            from file in SourceFiles("*.xaml").Concat(SourceFiles("*.cs"))
            let localKeys = file.EndsWith(".xaml") ? KeysDefinedIn(file).ToHashSet() : []
            from line in File.ReadLines(file).Select((text, index) => (text, number: index + 1))
            from Match match in ResourceReference().Matches(line.text)
            let key = match.Groups["key"].Value
            where !themeKeys.Contains(key) && !localKeys.Contains(key)
            select $"{Relative(file)}({line.number}): unknown resource key '{key}'";

        AssertNoViolations(violations);
    }

    // Every file in Palettes/ is a theme, defines the same keys as the others, and is generated from
    // design-tokens.json (edit that, run eng/generate-tokens.ps1).
    [Fact]
    public void Palettes_DefineTheSameKeys_AndAreGenerated()
    {
        var files = Directory.GetFiles(Path.Combine(ThemeDirectory, "Palettes"), "*.xaml");
        Assert.True(files.Length >= 2);

        var expected = KeysDefinedIn(files[0]).ToHashSet();
        foreach (var file in files)
        {
            var keys = KeysDefinedIn(file).ToHashSet();
            Assert.True(expected.SetEquals(keys),
                $"{Path.GetFileName(file)} differs from {Path.GetFileName(files[0])}: missing {string.Join(", ", expected.Except(keys))}; extra {string.Join(", ", keys.Except(expected))}");
            Assert.Contains("GENERATED from Theming/design-tokens.json", File.ReadAllText(file));
        }

        Assert.Contains("GENERATED from Theming/design-tokens.json", File.ReadAllText(Path.Combine(ThemeDirectory, "Metrics.xaml")));
    }

    // Brush.Accent is the accent as a fill. A thin mark (a tab line, a focus border, a progress bar) uses
    // Brush.Accent.Indicator, which is the accent itself unless it is too faint on the surfaces, and text uses
    // Brush.Accent.Text. A border or stroke may be Brush.Accent only as the edge of an accent fill: the line
    // before or after it sets the same element's Background or Fill to Brush.Accent (a checked box, a toggle).
    [Fact]
    public void Accent_IsOnlyUsedAsAFill_MarksUseTheIndicator()
    {
        var mark = new Regex(@"(BorderBrush|Stroke|Foreground|Color)\s*=\s*""\{DynamicResource Brush\.Accent\}""|Property=""(BorderBrush|Stroke|Foreground)""\s+Value=""\{DynamicResource Brush\.Accent\}""");
        var fill = new Regex(@"Property=""(Background|Fill)""\s+Value=""\{DynamicResource Brush\.Accent\}""");

        var violations =
            from file in SourceFiles("*.xaml", includeTheme: true)
            where !file.Contains($"{Path.DirectorySeparatorChar}Palettes{Path.DirectorySeparatorChar}")
            let lines = File.ReadAllLines(file)
            from index in Enumerable.Range(0, lines.Length)
            where mark.IsMatch(lines[index])
            where !((index > 0 && fill.IsMatch(lines[index - 1])) || (index + 1 < lines.Length && fill.IsMatch(lines[index + 1])))
            select $"{Relative(file)}({index + 1}): use Brush.Accent.Indicator for a mark";

        AssertNoViolations(violations);
    }

    // A view's own implicit or keyed style for a control replaces the theme's base style unless
    // it is based on it, which would silently drop that control out of the redesign.
    [Fact]
    public void Views_BaseControlStylesOnTheThemeStyle()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            from style in Load(file).Descendants().Where(e => e.Name.LocalName == "Style")
            let targetType = TargetTypeOf(style)
            where targetType is not null && typeof(Control).IsAssignableFrom(targetType)
                && style.Attribute("BasedOn") is null
            select $"{Relative(file)}({Line(style)}): Style for {targetType.Name} needs BasedOn=\"{{StaticResource {{x:Type {targetType.Name}}}}}\"";

        AssertNoViolations(violations);
    }

    // Windows' standard title bar stays light in a dark theme (known-bugs #9). Window.Dialog draws the
    // title bar in the palette, so every window but the main one (which draws its own) and the
    // LauncherWindow (fixed-size 16 px own chrome per section 3.8) must use it.
    [Fact]
    public void Windows_ExceptTheMainOne_UseTheDialogStyle()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            let name = Path.GetFileName(file)
            where name is not ("MainWindow.xaml" or "LauncherWindow.xaml")
            let root = Load(file).Root!
            where root.Name.LocalName == "Window"
                && root.Attribute("Style")?.Value != "{DynamicResource Window.Dialog}"
            select $"{Relative(file)}({Line(root)}): a window needs Style=\"{{DynamicResource Window.Dialog}}\" for the themed title bar";

        AssertNoViolations(violations);
    }

    // Known bug #5: a splitter that cannot be seen leaves an area with no visible edge. Every splitter
    // in a view uses GridSplitter.Pane, whose handle is always drawn, and sets which way it resizes.
    [Fact]
    public void GridSplitters_InViews_UseThePaneStyle()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            from splitter in Load(file).Descendants().Where(e => e.Name.LocalName == "GridSplitter")
            let style = splitter.Attribute("Style")?.Value
            let direction = splitter.Attribute("ResizeDirection")?.Value
            where style != "{DynamicResource GridSplitter.Pane}" || direction is not ("Rows" or "Columns")
            select $"{Relative(file)}({Line(splitter)}): a GridSplitter needs Style=\"{{DynamicResource GridSplitter.Pane}}\" and ResizeDirection=\"Rows\" or \"Columns\"";

        AssertNoViolations(violations);
    }

    [Fact]
    public void PillRadius_IsUsedOnlyInButtonChipAndSegmentedStyles()
    {
        var violations =
            from file in SourceFiles("*.xaml", includeTheme: true)
            from element in Load(file).Descendants()
            where element.Attributes().SelectMany(attribute => ResourceReference().Matches(attribute.Value))
                .Any(match => match.Groups["key"].Value is var key && (key == "Radius.Pill" || key.StartsWith("Radius.Pill.", StringComparison.Ordinal)))
            where !element.AncestorsAndSelf().Any(IsPillStyle)
            select $"{Relative(file)}({Line(element)}): pill radii belong in button, chip and segmented styles";

        AssertNoViolations(violations);
    }

    [Fact]
    public void Views_HaveAtMostOnePrimaryButton()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            from button in Load(file).Descendants().Where(element => element.Name.LocalName == "Button"
                && element.Attribute("Style")?.Value == "{DynamicResource Button.Primary}").Skip(1)
            select $"{Relative(file)}({Line(button)}): choose one primary button for the view";

        AssertNoViolations(violations);
    }

    [Fact]
    public void Views_DoNotUseAccentFilledButtons()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            from button in Load(file).Descendants().Where(element => element.Name.LocalName == "Button")
            let background = button.Attribute("Background")?.Value
            where background is not null && background.Contains("Brush.Accent", StringComparison.Ordinal)
            select $"{Relative(file)}({Line(button)}): buttons use inverted Primary or tonal Secondary, never Brush.Accent";

        AssertNoViolations(violations);
    }

    [Fact]
    public void Xaml_UsesNoOldMotionTokenNames()
    {
        var oldNames = new HashSet<string>(StringComparer.Ordinal) { "Motion.Fast", "Motion.Normal", "Motion.Slow" };
        var violations =
            from file in SourceFiles("*.xaml", includeTheme: true)
            from element in Load(file).Descendants()
            from attribute in element.Attributes()
            from Match match in ResourceReference().Matches(attribute.Value)
            where oldNames.Contains(match.Groups["key"].Value)
            select $"{Relative(file)}({Line(element)}): replace {match.Groups["key"].Value} with Micro/Short/Medium/Long";

        AssertNoViolations(violations);
    }

    [Fact]
    public void Views_UseNoIndeterminateProgressBar()
    {
        var violations =
            from file in SourceFiles("*.xaml")
            from bar in Load(file).Descendants().Where(element => element.Name.LocalName == "ProgressBar")
            where bar.Attribute("IsIndeterminate") is not null
            select $"{Relative(file)}({Line(bar)}): use ActivityLine for indeterminate running work";

        AssertNoViolations(violations);
    }

    [Fact]
    public void IconOnlyButtons_HaveToolTipAndAutomationName()
    {
        var nsPresentation = XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml/presentation");
        var iconStyles = new[] { "Button.Icon", "Button.Activity", "ToggleButton.Activity" };

        var violations =
            from file in SourceFiles("*.xaml")
            from element in Load(file).Descendants()
            where element.Name.LocalName is "Button" or "ToggleButton"
            let style = element.Attribute("Style")?.Value ?? string.Empty
            where iconStyles.Any(key => style.Contains(key, StringComparison.Ordinal))
            let hasToolTip = element.Attribute("ToolTip") is { Value: { Length: > 0 } }
                || element.Element(nsPresentation + $"{element.Name.LocalName}.ToolTip") is not null
            let hasAutomation = element.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.Name" && !string.IsNullOrEmpty(a.Value))
            where !hasToolTip || !hasAutomation
            select $"{Relative(file)}({Line(element)}): icon-only button needs both ToolTip and AutomationProperties.Name";

        AssertNoViolations(violations);
    }

    [Fact]
    public void InteractiveTemplates_UseStateLayerInsteadOfBrushSwaps()
    {
        var files = new[]
        {
            "Controls/Buttons.xaml",
            "Controls/Menus.xaml",
            "Controls/Lists.xaml",
            "Controls/Tabs.xaml",
            "Controls/Window.xaml",
            "Controls/Inputs.xaml",
            "Controls/Disclosure.xaml",
            "Controls/Choices.xaml",
        };

        var violations = new List<string>();
        foreach (var relative in files)
        {
            var path = Path.Combine(ThemeDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            var doc = Load(path);
            foreach (var template in doc.Descendants().Where(e => e.Name.LocalName == "ControlTemplate"))
            {
                var triggers = template.Descendants().Where(e => e.Name.LocalName == "Trigger").ToList();
                var hasHoverOrPress = triggers.Any(t => t.Attribute("Property")?.Value is "IsMouseOver" or "IsPressed" or "IsHighlighted");
                if (!hasHoverOrPress)
                    continue;

                var targetType = template.Attribute("TargetType")?.Value;
                var styleKey = template.Ancestors().FirstOrDefault(e => e.Name.LocalName == "Style")
                    ?.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value;
                var templateKey = template.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value;

                if (targetType is "Thumb" or "CheckBox" or "avalonDockControls:LayoutDocumentTabItem"
                    || (targetType == "RadioButton" && styleKey != "ToggleButton.LogFilter")
                    || templateKey == "TreeView.Expander" || styleKey == "TreeView.Expander")
                    continue;

                if (!template.Descendants().Any(e => e.Name.LocalName == "StateLayer"))
                    violations.Add($"{Relative(path)}({Line(template)}): interactive template is missing StateLayer");

                var badBrushSwap = triggers
                    .Where(t => t.Attribute("Property")?.Value is "IsMouseOver" or "IsPressed" or "IsHighlighted")
                    .SelectMany(t => t.Elements().Where(e => e.Name.LocalName == "Setter"))
                    .FirstOrDefault(s => s.Attribute("Property")?.Value == "Background"
                        && s.Attribute("Value")?.Value is "{DynamicResource Brush.Surface.Hover}" or "{DynamicResource Brush.Surface.Pressed}");
                if (badBrushSwap is not null)
                    violations.Add($"{Relative(path)}({Line(badBrushSwap)}): use StateLayer instead of swapping {badBrushSwap.Attribute("Value")?.Value}");
            }
        }

        AssertNoViolations(violations);
    }

    private static bool IsPillStyle(XElement element) =>
        element.Name.LocalName is "Style" or "ControlTemplate" &&
        (element.Attribute("TargetType")?.Value is "Button" or "ButtonBase" or "ToggleButton"
            || element.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value is var key
                && (key?.StartsWith("Border.Chip", StringComparison.Ordinal) == true
                    || key?.StartsWith("Segmented.", StringComparison.Ordinal) == true
                    || key == "ToggleButton.LogFilter"));

    // Attribute and Setter values for the matching properties that are literals instead of
    // resource references.
    private static IEnumerable<string> PropertyLiterals(Func<string, bool> isProperty) =>
        from file in SourceFiles("*.xaml")
        from element in Load(file).Descendants()
        from violation in ElementLiterals(element, isProperty)
        select $"{Relative(file)}({Line(element)}): {violation}";

    private static IEnumerable<string> ElementLiterals(XElement element, Func<string, bool> isProperty,
        Func<string, bool>? isAllowed = null)
    {
        bool IsForbidden(string value) => !IsMarkupExtension(value) && isAllowed?.Invoke(value) != true;

        foreach (var attribute in element.Attributes())
        {
            if (!attribute.IsNamespaceDeclaration && isProperty(attribute.Name.LocalName) && IsForbidden(attribute.Value))
                yield return $"{attribute.Name.LocalName}=\"{attribute.Value}\"";
        }

        if (element.Name.LocalName == "Setter"
            && element.Attribute("Property")?.Value is { } property && isProperty(property)
            && element.Attribute("Value")?.Value is { } value && IsForbidden(value))
        {
            yield return $"Setter {property} = \"{value}\"";
        }
    }

    private static IEnumerable<string> SpacingLiterals(XElement element)
    {
        static bool IsSpacing(string name) => Last(name) is "Margin" or "Padding";
        static bool IsZero(string value) => value.Trim() == "0";

        foreach (var violation in ElementLiterals(element, IsSpacing, IsZero))
            yield return violation;

        var name = element.Name.LocalName;
        var valueElement = name.Contains('.') && IsSpacing(name) ? element : null;
        if (name == "Setter" && element.Attribute("Property")?.Value is { } property && IsSpacing(property))
        {
            name = property;
            valueElement = element.Element(element.Name.Namespace + "Setter.Value");
        }

        if (valueElement is not null
            && (!valueElement.HasElements || valueElement.Elements().Any(child => child.Name.LocalName == "Thickness"))
            && !IsMarkupExtension(valueElement.Value) && !IsZero(valueElement.Value))
        {
            yield return $"{name} = \"{valueElement.Value.Trim()}\"";
        }
    }

    // The type a Style targets, if it is a WPF control written without a namespace prefix.
    private static Type? TargetTypeOf(XElement style)
    {
        var name = style.Attribute("TargetType")?.Value;
        if (name is null)
            return null;

        name = name.Replace("{x:Type", "").Trim(' ', '{', '}');
        return name.Contains(':') ? null : typeof(Control).Assembly.GetType($"System.Windows.Controls.{name}");
    }

    private static IEnumerable<string> KeysDefinedIn(string file) =>
        Load(file).Descendants()
            .Select(e => e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value)
            .OfType<string>();

    private static IEnumerable<string> SourceFiles(string pattern, bool includeTheme = false) =>
        Directory.EnumerateFiles(AppDirectory, pattern, SearchOption.AllDirectories)
            .Where(file => !IsUnder(file, "bin") && !IsUnder(file, "obj"))
            .Where(file => includeTheme || !file.StartsWith(ThemeDirectory, StringComparison.OrdinalIgnoreCase));

    private static bool IsUnder(string file, string folder) =>
        Path.GetRelativePath(AppDirectory, file).StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static XDocument Load(string file) => XDocument.Load(file, LoadOptions.SetLineInfo);

    private static int Line(XElement element) => ((IXmlLineInfo)element).LineNumber;

    private static string Relative(string file) => Path.GetRelativePath(AppDirectory, file);

    private static void AssertNoViolations(IEnumerable<string> violations)
    {
        var list = violations.ToList();
        Assert.True(list.Count == 0, "Use the theme's resources instead:" + Environment.NewLine + string.Join(Environment.NewLine, list));
    }

    internal static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Cinder.slnx")))
                return directory.FullName;
        }

        throw new InvalidOperationException("Could not find Cinder.slnx above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"\bBrushes\.\w|\bColors\.\w|\bColor\.From(Rgb|Argb|ScRgb)\b|new\s+FontFamily\s*\(")]
    private static partial Regex CodeLiteral();

    // {DynamicResource Key}, {StaticResource Key} and DynamicResourceExtension("Key"), for plain keys.
    [GeneratedRegex(@"\{(?:Dynamic|Static)Resource\s+(?<key>[\w.]+)\s*\}|DynamicResourceExtension\(""(?<key>[\w.]+)""\)")]
    private static partial Regex ResourceReference();
}
