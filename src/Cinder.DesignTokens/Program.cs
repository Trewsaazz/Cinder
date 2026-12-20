using Cinder.DesignTokens;

// dotnet run --project src/Cinder.DesignTokens [-- --check]
// Writes the palette and metrics XAML from Theming/design-tokens.json; --check only reports files that differ.
var check = args.Contains("--check");
var themingDirectory = FindThemingDirectory();

// --file <path> reads another token file (to try themes out without touching the real one).
var fileIndex = Array.IndexOf(args, "--file");
var tokensPath = fileIndex >= 0 && fileIndex + 1 < args.Length ? args[fileIndex + 1] : Path.Combine(themingDirectory, Generator.TokensFile);

if (args.Contains("--report"))
    return Report(TokenFile.Load(tokensPath));

try
{
    var tokens = TokenFile.Load(tokensPath);
    var stale = new List<string>();
    foreach (var (relativePath, content) in Generator.Generate(tokens))
    {
        var path = Path.Combine(themingDirectory, relativePath);
        var current = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : null;
        if (current == content)
            continue;

        stale.Add(relativePath);
        if (!check)
            File.WriteAllText(path, content);
    }

    foreach (var file in stale)
        Console.WriteLine($"{(check ? "out of date" : "wrote")} Theming/{file}");
    Console.WriteLine(stale.Count == 0 ? "Everything is up to date." : $"{stale.Count} file(s) {(check ? "differ" : "written")}.");
    return check && stale.Count > 0 ? 1 : 0;
}
catch (Exception ex) when (ex is FormatException or KeyNotFoundException or InvalidOperationException or IOException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

static string FindThemingDirectory()
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
    {
        var candidate = Path.Combine(directory.FullName, "src", "Cinder.App", "Theming");
        if (Directory.Exists(candidate))
            return candidate;
    }

    throw new IOException("Run it from inside the Cinder repository.");
}

// For tuning the rules: each theme's contrast failures, then the same for the palette derived from its seeds
// alone, and how far each derived colour is from the one the theme actually uses.
static int Report(TokenFile tokens)
{
    foreach (var theme in tokens.Themes)
    {
        var actual = PaletteDeriver.Derive(theme);
        Console.WriteLine($"== {theme.Name}");
        foreach (var failure in ContrastRules.Check(theme.Name, actual))
            Console.WriteLine($"  {failure}");

        var syntax = actual.Keys.Where(k => k.StartsWith("Brush.Syntax.", StringComparison.Ordinal)).ToList();
        var closest = (from a in syntax from b in syntax where string.CompareOrdinal(a, b) < 0
                       select (a, b, d: ColorMath.Distance(actual.Colour(a), actual.Colour(b)))).MinBy(x => x.d);
        Console.WriteLine($"  closest syntax pair: {closest.a} / {closest.b} = {closest.d:0.000}");
        var accentStatus = new[] { "Success", "Warning", "Error", "Info" }
            .Select(n => (n, d: ColorMath.Distance(actual.Colour("Brush.Accent"), actual.Colour($"Brush.Status.{n}")))).MinBy(x => x.d);
        Console.WriteLine($"  closest status to the accent: {accentStatus.n} = {accentStatus.d:0.000}");
        var disabled = ColorMath.Contrast(ColorMath.WithAlpha(actual.Colour("Brush.Text.Primary"), 0.45), actual.Colour("Brush.Surface.Panel"));
        Console.WriteLine($"  disabled text on a panel: {disabled:0.00}:1");

        var derived = PaletteDeriver.Derive(theme with { Overrides = new Dictionary<string, TokenValue>() });
        Console.WriteLine($"  -- from the seeds alone");
        foreach (var failure in ContrastRules.Check(theme.Name, derived))
            Console.WriteLine($"  {failure}");
        foreach (var key in actual.Keys.Where(k => PaletteLayout.Kinds[k] is TokenKind.Brush or TokenKind.Colour))
        {
            var distance = ColorMath.Distance(actual.Colour(key), derived.Colour(key));
            if (distance > 0.02)
                Console.WriteLine($"  {key}: used {actual.Colour(key)}, derived {derived.Colour(key)} (distance {distance:0.000})");
        }
    }

    return 0;
}
