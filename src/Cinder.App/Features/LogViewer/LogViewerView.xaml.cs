using System.Windows.Controls;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Cinder.App.Features.LogViewer;

public partial class LogViewerView : UserControl
{
    public LogViewerView() => InitializeComponent();

    private LogViewerViewModel? Model => DataContext as LogViewerViewModel;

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
