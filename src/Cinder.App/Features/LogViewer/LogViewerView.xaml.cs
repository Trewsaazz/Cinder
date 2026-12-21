using System.Windows.Controls;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using System.ComponentModel;
using Cinder.App.Features.Search;

namespace Cinder.App.Features.LogViewer;

public partial class LogViewerView : UserControl
{
    private ulong? _pendingMatch;

    public LogViewerView()
    {
        InitializeComponent();
        DataContextChanged += OnModelChanged;
        Loaded += (_, _) => OnSearchMatchNavigated(this, EventArgs.Empty);
    }

    private LogViewerViewModel? Model => DataContext as LogViewerViewModel;

    private void OnModelChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is LogViewerViewModel previous)
        {
            previous.SearchMatchNavigated -= OnSearchMatchNavigated;
            previous.PropertyChanged -= OnModelPropertyChanged;
        }
        if (e.NewValue is LogViewerViewModel current)
        {
            current.SearchMatchNavigated += OnSearchMatchNavigated;
            current.PropertyChanged += OnModelPropertyChanged;
        }
        OnSearchMatchNavigated(this, EventArgs.Empty);
    }

    private void OnSearchMatchNavigated(object? sender, EventArgs e)
    {
        _pendingMatch = Model?.Search.SelectedMatch?.Index;
        if (_pendingMatch.HasValue) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ScrollToSelectedMatch);
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_pendingMatch.HasValue && e.PropertyName == nameof(LogViewerViewModel.DisplayRows))
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ScrollToSelectedMatch);
    }

    private void ScrollToSelectedMatch()
    {
        if (_pendingMatch is not { } index || Model?.Search.SelectedMatch is not { } match || match.Index != index) return;
        var row = Model.DisplayRows.FirstOrDefault(item => item.Line.Number == match.LineNumber);
        if (row is null || !row.Highlights.Any(span => span.Selected)) return;
        TextScroll.UpdateLayout();
        var container = TextRows.ItemContainerGenerator.ContainerFromItem(row);
        if (container is null || FindTextBlock(container) is not { } block) return;
        var selected = block.Inlines.OfType<Run>().FirstOrDefault(HighlightedText.IsSelected);
        if (selected is null) return;
        var rect = selected.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (rect.IsEmpty) return;
        if (rect.Left < TextScroll.HorizontalOffset || rect.Right > TextScroll.HorizontalOffset + TextScroll.ViewportWidth)
        {
            TextScroll.ScrollToHorizontalOffset(Math.Max(0, rect.Left - 16));
            TextScroll.UpdateLayout();
        }
        _pendingMatch = null;
    }

    private static TextBlock? FindTextBlock(DependencyObject parent)
    {
        if (parent is TextBlock block) return block;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            if (FindTextBlock(VisualTreeHelper.GetChild(parent, index)) is { } child) return child;
        return null;
    }

    private async void OnViewportLoaded(object sender, RoutedEventArgs e) => await UpdateViewportAsync();
    private async void OnViewportChanged(object sender, SizeChangedEventArgs e) => await UpdateViewportAsync();
    private async void OnTextScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportHeightChange != 0)
            await UpdateViewportAsync();
    }

    private Task UpdateViewportAsync()
    {
        if (RowsHost.ActualHeight <= 0 || TryFindResource("LineHeight.Body") is not double height || height <= 0 || Model is not { } model)
            return Task.CompletedTask;
        var available = TextScroll?.ViewportHeight > 0 ? Math.Min(RowsHost.ActualHeight, TextScroll.ViewportHeight) : RowsHost.ActualHeight;
        return model.ResizeViewportAsync((int)Math.Floor(available / height));
    }

    private async void OnScroll(object sender, ScrollEventArgs e)
    {
        if (Model is { } model)
            await model.ScrollToAsync(e.NewValue);
    }

    private async void OnSliceScroll(object sender, ScrollEventArgs e)
    {
        if (Model is { } model)
        {
            await model.ScrollLongLineAsync(e.NewValue);
            TextScroll.ScrollToHorizontalOffset(0);
        }
    }

    private async void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Model is not { } model) return;
        var lines = SystemParameters.WheelScrollLines;
        if (lines < 0) lines = model.ViewportLineCount;
        if (lines == 0 || e.Delta == 0) return;
        e.Handled = true;
        await model.MoveByAsync(-Math.Sign(e.Delta) * Math.Max(1, Math.Abs(e.Delta) / Mouse.MouseWheelDeltaForOneLine) * lines);
    }

    private void OnRowsClicked(object sender, MouseButtonEventArgs e) => RowsHost.Focus();

    private void OnGutterClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: HighlightedLine row } && Model is { } model)
        {
            model.Annotations.SelectLine(row.Line.Number);
            if (!model.Annotations.IsVisible) model.Annotations.ShowCommand.Execute(null);
        }
    }

    private async void OnViewportKeyDown(object sender, KeyEventArgs e)
    {
        if (Model is not { } model) return;
        var navigation = e.Key switch
        {
            Key.Up => model.MoveByAsync(-1),
            Key.Down => model.MoveByAsync(1),
            Key.PageUp => model.MoveByAsync(-model.ViewportLineCount),
            Key.PageDown => model.MoveByAsync(model.ViewportLineCount),
            Key.Home => model.NavigateAsync(0),
            Key.End => model.NavigateAsync(ulong.MaxValue),
            _ => null,
        };
        if (navigation is null) return;
        e.Handled = true;
        await navigation;
    }
}
