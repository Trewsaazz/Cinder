using System.Text;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

internal enum LogEncoding : uint { Auto, Utf8, Utf16Le, Utf16Be, Windows1252 }
internal enum LogLineMode : uint { Auto, Lf, Crlf }
[Flags]
internal enum DetectedLineEndings : uint { None = 0, Lf = 1, Crlf = 2, Mixed = Lf | Crlf }

internal readonly record struct LogFormatOptions(LogEncoding Encoding, LogLineMode LineMode);
internal readonly record struct LogFormatInfo(LogEncoding Encoding, DetectedLineEndings DetectedEndings, int BomBytes);
internal sealed record FormatChoice<T>(T Value, string Label);

internal static class LogFormat
{
    public static IReadOnlyList<FormatChoice<LogEncoding>> Encodings { get; } =
    [
        new(LogEncoding.Auto, Strings.Log_FormatAuto), new(LogEncoding.Utf8, Strings.Log_FormatUtf8),
        new(LogEncoding.Utf16Le, Strings.Log_FormatUtf16Le), new(LogEncoding.Utf16Be, Strings.Log_FormatUtf16Be),
        new(LogEncoding.Windows1252, Strings.Log_FormatWindows1252),
    ];

    public static IReadOnlyList<FormatChoice<LogLineMode>> LineModes { get; } =
    [new(LogLineMode.Auto, Strings.Log_FormatAuto), new(LogLineMode.Lf, Strings.Log_FormatLf), new(LogLineMode.Crlf, Strings.Log_FormatCrlf)];

    public static string Describe(LogFormatInfo info, LogFormatOptions options, DetectedLineEndings observed)
    {
        var encoding = Encodings.First(choice => choice.Value == info.Encoding).Label;
        var endings = (info.DetectedEndings | observed) switch
        {
            DetectedLineEndings.Lf => Strings.Log_FormatLf,
            DetectedLineEndings.Crlf => Strings.Log_FormatCrlf,
            DetectedLineEndings.Mixed => Strings.Log_FormatMixed,
            _ => Strings.Log_FormatNoEnding,
        };
        return options.LineMode == LogLineMode.Auto
            ? string.Format(Strings.Log_FormatDescription, encoding, endings)
            : string.Format(Strings.Log_FormatOverrideDescription, encoding, LineModes.First(choice => choice.Value == options.LineMode).Label, endings);
    }

    public static string Decode(LogEncoding encoding, ReadOnlySpan<byte> bytes, bool complete)
    {
        var decoder = GetEncoding(encoding);
        if (complete) return decoder.GetString(bytes);
        var characters = new char[decoder.GetMaxCharCount(bytes.Length)];
        decoder.GetDecoder().Convert(bytes, characters, flush: false, out _, out var count, out _);
        return new string(characters, 0, count);
    }

    public static int CountCharacters(LogEncoding encoding, ReadOnlySpan<byte> bytes) => GetEncoding(encoding).GetCharCount(bytes);

    internal static Encoding GetEncoding(LogEncoding encoding) => encoding switch
    {
        LogEncoding.Utf16Le => Encoding.Unicode,
        LogEncoding.Utf16Be => Encoding.BigEndianUnicode,
        LogEncoding.Windows1252 => CodePagesEncodingProvider.Instance.GetEncoding(1252)!,
        _ => Encoding.UTF8,
    };

    // Bare CR/LF characters inside an explicitly interpreted line are displayed as control pictures
    // so they cannot create a second visual row with the same line number.
    public static string DisplayLine(string text) => text.Replace('\r', '\u240D').Replace('\n', '\u240A');

    public static string DisplayPreview(string text, LogLineMode mode)
    {
        var display = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n' && mode != LogLineMode.Lf)
            {
                display.Append('\n');
                index++;
            }
            else if (character == '\r') display.Append('\u240D');
            else if (character == '\n' && mode == LogLineMode.Crlf) display.Append('\u240A');
            else display.Append(character);
        }
        return display.ToString();
    }
}
