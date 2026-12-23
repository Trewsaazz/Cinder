using System.Text.Json;
using Cinder.App.Features.Search;

namespace Cinder.App.Features.LogViewer;

internal sealed record StructuredRow(IReadOnlyList<string> Cells, string Raw, HighlightedLine? Highlight = null);

internal static class StructuredRows
{
    internal static IReadOnlyList<string> Discover(IEnumerable<LogLine> rows) =>
        rows.SelectMany(row => Parse(row)?.Keys.AsEnumerable() ?? [])
            .Distinct(StringComparer.Ordinal).Take(64).ToArray();

    internal static StructuredRow Project(LogLine row, IReadOnlyList<string> fields)
    {
        var values = Parse(row);
        return new(fields.Select(field => values?.GetValueOrDefault(field) ?? string.Empty).ToArray(), row.DisplayText);
    }

    private static Dictionary<string, string>? Parse(LogLine line)
    {
        // Only complete bounded rows are parsed. The original slice is always shown in Raw.
        if (line.IsTruncated || line.SliceOffset != 0) return null;
        try
        {
            using var document = JsonDocument.Parse(line.Text);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
                result[property.Name] = LogFormat.DisplayLine(property.Value.ValueKind == JsonValueKind.String
                    ? property.Value.GetString() ?? string.Empty : property.Value.GetRawText());
            return result;
        }
        catch (JsonException) { return null; }
    }
}
