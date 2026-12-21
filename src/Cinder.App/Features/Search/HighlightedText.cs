using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Cinder.App.Features.Annotations;

namespace Cinder.App.Features.Search;

internal static class HighlightedText
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached("Row", typeof(HighlightedLine),
        typeof(HighlightedText), new PropertyMetadata(null, OnRowChanged));
    private static readonly DependencyProperty SelectedProperty = DependencyProperty.RegisterAttached("Selected", typeof(bool),
        typeof(HighlightedText), new PropertyMetadata(false));

    public static void SetRow(DependencyObject element, HighlightedLine? value) => element.SetValue(RowProperty, value);
    public static HighlightedLine? GetRow(DependencyObject element) => (HighlightedLine?)element.GetValue(RowProperty);
    public static bool IsSelected(Run run) => (bool)run.GetValue(SelectedProperty);

    private static void OnRowChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock block) return;
        block.Inlines.Clear();
        block.ClearValue(TextBlock.ForegroundProperty);
        if (e.NewValue is not HighlightedLine row) return;
        if (row.Rule is { } rule)
            block.SetResourceReference(TextBlock.ForegroundProperty, rule.Colour switch
            {
                HighlightColour.Warning => "Brush.Status.Warning",
                HighlightColour.Error => "Brush.Status.Error",
                HighlightColour.Success => "Brush.Status.Success",
                _ => "Brush.Status.Info"
            });
        var text = row.Line.DisplayText;
        var position = 0;
        foreach (var span in row.Highlights)
        {
            if (span.Start < position || span.Start > text.Length) continue;
            if (span.Start > position) block.Inlines.Add(new Run(text[position..span.Start]));
            var length = Math.Min(span.Length, text.Length - span.Start);
            var run = new Run(length == 0 ? "▏" : text.Substring(span.Start, length));
            run.SetResourceReference(TextElement.BackgroundProperty, "Brush.Editor.SearchMatch");
            if (span.Selected)
            {
                run.TextDecorations = TextDecorations.Underline;
                run.SetValue(SelectedProperty, true);
            }
            block.Inlines.Add(run);
            position = span.Start + length;
        }
        if (position < text.Length) block.Inlines.Add(new Run(text[position..]));
    }
}
