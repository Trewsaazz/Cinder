using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Cinder.App.Features.Search;

public partial class SearchView : UserControl
{
    public SearchView()
    {
        InitializeComponent();
        DataContextChanged += OnModelChanged;
        IsVisibleChanged += (_, _) => { if (IsVisible) FocusQuery(); };
    }

    private SearchViewModel? Model => DataContext as SearchViewModel;
    private void OnModelChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is SearchViewModel previous) previous.FocusRequested -= OnFocusRequested;
        if (e.NewValue is SearchViewModel current) current.FocusRequested += OnFocusRequested;
    }

    private void OnFocusRequested(object? sender, EventArgs e) => FocusQuery();
    private void FocusQuery() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (IsVisible) { QueryBox.Focus(); QueryBox.SelectAll(); } });

    private async void OnResultsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Model is { } model && TryFindResource("Height.TitleBar") is double height && height > 0 && e.NewSize.Height > 0)
            await model.ResizeResultsAsync((int)Math.Floor(e.NewSize.Height / height));
    }

    private async void OnResultsScroll(object sender, ScrollEventArgs e)
    {
        if (Model is { } model) await model.ScrollResultsAsync(e.NewValue);
    }

    private async void OnResultClicked(object sender, RoutedEventArgs e)
    {
        if (Model is { } model && sender is Button { DataContext: SearchMatch match })
            await model.SelectIndexAsync(match.Index);
    }

    private async void OnResultsWheel(object sender, MouseWheelEventArgs e)
    {
        if (Model is not { } model || e.Delta == 0) return;
        e.Handled = true;
        await model.ScrollResultsAsync(model.ScrollPosition - 3 * Math.Sign(e.Delta));
    }
}
