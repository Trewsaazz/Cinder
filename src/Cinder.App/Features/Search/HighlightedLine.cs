using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Resources;
using Cinder.App.Features.Annotations;

namespace Cinder.App.Features.Search;

internal readonly record struct TextHighlight(int Start, int Length, bool Selected);

internal sealed record HighlightedLine(LogLine Line, IReadOnlyList<TextHighlight> Highlights, HighlightRule? Rule = null, LineAnnotation? Annotation = null)
{
    public string Marks => (Annotation?.Bookmarked == true ? Strings.Annotation_BookmarkMarker : string.Empty) +
        (!string.IsNullOrEmpty(Annotation?.Note) ? Strings.Annotation_NoteMarker : string.Empty) +
        (Rule is not null ? Strings.Annotation_RuleMarker : string.Empty);
    public string MarkDetails => string.Join(Environment.NewLine, new[]
    {
        Annotation?.Bookmarked == true ? Strings.Annotation_Bookmarked : null,
        !string.IsNullOrEmpty(Annotation?.Note) ? string.Format(Strings.Annotation_NoteDetail, Annotation.Note) : null,
        Rule is not null ? string.Format(Strings.Annotation_RuleDetail, Rule.Pattern) : null
    }.Where(text => !string.IsNullOrEmpty(text)));

    internal static byte[] Source(LogLine line) => line.SourceBytes ?? Encoding.UTF8.GetBytes(line.Text);

    public static HighlightedLine Create(LogLine line, IReadOnlyList<MatchRange> ranges, ulong? selected)
    {
        var bytes = Source(line);
        var end = line.SliceOffset + (ulong)bytes.Length;
        var prefix = line.SliceOffset > 0 && line.Text.Length > 0 ? Strings.Log_PreviousText.Length : 0;
        var spans = new List<TextHighlight>();
        var sourcePosition = 0;
        var textPosition = 0;
        foreach (var range in ranges)
        {
            var absoluteStart = Math.Max(range.Offset, line.SliceOffset);
            var absoluteEnd = Math.Min(range.Offset + range.Length, end);
            if (absoluteStart > absoluteEnd) continue;
            var start = (int)(absoluteStart - line.SliceOffset);
            var stop = (int)(absoluteEnd - line.SliceOffset);
            if (start < sourcePosition) continue;
            textPosition += LogFormat.CountCharacters(line.SourceEncoding, bytes.AsSpan(sourcePosition, start - sourcePosition));
            var length = LogFormat.CountCharacters(line.SourceEncoding, bytes.AsSpan(start, stop - start));
            var highlight = new TextHighlight(prefix + Math.Min(textPosition, line.Text.Length),
                Math.Min(length, Math.Max(0, line.Text.Length - textPosition)), range.Index == selected);
            // Adjacent matched characters can share one run (important for very dense results).
            if (spans.Count != 0 && highlight.Length > 0 && spans[^1] is { Length: > 0 } previous &&
                previous.Start + previous.Length == highlight.Start && previous.Selected == highlight.Selected)
                spans[^1] = previous with { Length = previous.Length + highlight.Length };
            else spans.Add(highlight);
            textPosition += length;
            sourcePosition = stop;
        }
        return new(line, spans);
    }
}
