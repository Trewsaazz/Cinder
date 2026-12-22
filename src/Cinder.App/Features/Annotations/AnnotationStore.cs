using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cinder.App.Features.Annotations;

internal enum HighlightColour { Info, Warning, Error, Success }
internal sealed record HighlightRule(string Pattern, bool UseRegex, bool MatchCase, HighlightColour Colour)
{
    public Regex? Compile() => UseRegex ? new Regex(Pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking |
        (MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase), TimeSpan.FromMilliseconds(20)) : null;
}
internal sealed record LineAnnotation(ulong LineNumber, bool Bookmarked, string Note)
{
    public string Description => $"{LineNumber:N0}  {(Bookmarked ? "★ " : "")}{Note}";
}
internal sealed record AnnotationData(HighlightRule[] Rules, LineAnnotation[] Lines);

internal sealed class AnnotationStore(string directory)
{
    public AnnotationStore() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cinder", "annotations")) { }

    private string SettingsPath(string logPath, string? member)
    {
        var canonical = Path.GetFullPath(logPath).ToUpperInvariant();
        if (member is not null) canonical += "\0" + member;
        return Path.Combine(directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))) + ".json");
    }

    public AnnotationData Load(string path, string? member = null)
    {
        var settings = SettingsPath(path, member);
        if (!File.Exists(settings)) return new([], []);
        using var stream = File.OpenRead(settings);
        var data = JsonSerializer.Deserialize<AnnotationData>(stream);
        if (data is null || data.Rules is null || data.Lines is null || data.Rules.Length > AnnotationViewModel.RuleLimit ||
            data.Rules.Any(rule => rule is null || string.IsNullOrEmpty(rule.Pattern) || rule.Pattern.Length > 1024 || !Enum.IsDefined(rule.Colour)) ||
            data.Lines.Any(line => line is null || line.LineNumber == 0 || line.Note is null || line.Note.Length > 4096) ||
            data.Lines.Select(line => line.LineNumber).Distinct().Count() != data.Lines.Length)
            throw new JsonException("Invalid annotation data");
        return data;
    }

    public void Save(string path, AnnotationData data, string? member = null)
    {
        Directory.CreateDirectory(directory);
        var settings = SettingsPath(path, member);
        var temporary = settings + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(data));
            File.Move(temporary, settings, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
