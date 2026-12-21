using System.Text.RegularExpressions;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

internal enum LogLevel { Unknown, Trace, Debug, Info, Warning, Error, Fatal }

internal static partial class LogLevelDetector
{
    public const int PrefixCharacters = 256;

    [GeneratedRegex(@"(?<![\p{L}\p{N}_])(?:TRACE|DEBUG|INFO|WARN(?:ING)?|ERROR|FATAL|CRITICAL)(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LevelPattern();

    public static LogLevel Detect(string text)
    {
        var match = LevelPattern().Match(text, 0, Math.Min(text.Length, PrefixCharacters));
        if (!match.Success || (match.Index + match.Length == PrefixCharacters && text.Length > PrefixCharacters &&
            (char.IsLetterOrDigit(text[PrefixCharacters]) || text[PrefixCharacters] == '_'))) return LogLevel.Unknown;
        return match.Value.ToUpperInvariant() switch
        {
            "TRACE" => LogLevel.Trace,
            "DEBUG" => LogLevel.Debug,
            "INFO" => LogLevel.Info,
            "WARN" or "WARNING" => LogLevel.Warning,
            "ERROR" => LogLevel.Error,
            "FATAL" or "CRITICAL" => LogLevel.Fatal,
            _ => LogLevel.Unknown
        };
    }

    public static string Label(LogLevel level) => level switch
    {
        LogLevel.Trace => Strings.Level_Trace,
        LogLevel.Debug => Strings.Level_Debug,
        LogLevel.Info => Strings.Level_Info,
        LogLevel.Warning => Strings.Level_Warning,
        LogLevel.Error => Strings.Level_Error,
        LogLevel.Fatal => Strings.Level_Fatal,
        _ => string.Empty
    };
}
