using System.Windows.Controls;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using System.ComponentModel;
using Cinder.App.Features.Search;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

public partial class LogViewerView : UserControl
{
    private static readonly DependencyProperty CodeLineHeightProperty = DependencyProperty.Register(
        "CodeLineHeight", typeof(double), typeof(LogViewerView),
        new PropertyMetadata(18.2, (sender, args) =>
        {
            var view = (LogViewerView)sender;
            if (view.IsLoaded) view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _ = view.UpdateViewportAsync());
        }));
    private ulong? _pendingMatch;
    private LogViewerViewModel? _subscribedModel;
    private bool _restoringScroll;

    public LogViewerView()
    {
        InitializeComponent();
        SetResourceReference(CodeLineHeightProperty, "LineHeight.Code");
        DataContextChanged += OnModelChanged;
        Loaded += (_, _) => AttachModel();
        Unloaded += (_, _) => DetachModel();
        SizeChanged += (_, _) => UpdateLayoutForWidth();
    }

    private LogViewerViewModel? Model => DataContext as LogViewerViewModel;

    private void OnModelChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachModel();
        if (IsLoaded) AttachModel();
    }

    private void AttachModel()
    {
        if (Model is not { } current || ReferenceEquals(current, _subscribedModel)) return;
        _subscribedModel = current;
        current.SearchMatchNavigated += OnSearchMatchNavigated;
        current.PropertyChanged += OnModelPropertyChanged;
        current.Search.PropertyChanged += OnToolChanged;
        current.Annotations.PropertyChanged += OnToolChanged;
        current.Timeline.PropertyChanged += OnToolChanged;
        UpdateLayoutForWidth();
        _restoringScroll = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!ReferenceEquals(current, _subscribedModel)) return;
            TextScroll.ScrollToHorizontalOffset(current.HorizontalOffset);
            TextScroll.UpdateLayout();
            _restoringScroll = false;
            OnSearchMatchNavigated(this, EventArgs.Empty);
        });
    }

    private void DetachModel()
    {
        if (_subscribedModel is not { } previous) return;
        previous.SearchMatchNavigated -= OnSearchMatchNavigated;
        previous.PropertyChanged -= OnModelPropertyChanged;
        previous.Search.PropertyChanged -= OnToolChanged;
        previous.Annotations.PropertyChanged -= OnToolChanged;
        previous.Timeline.PropertyChanged -= OnToolChanged;
        _subscribedModel = null;
        _pendingMatch = null;
        _restoringScroll = true;
    }

    private void OnToolChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "IsVisible") UpdateLayoutForWidth();
    }

    private void UpdateLayoutForWidth()
    {
        if (ToolsHost is null || Model is not { } model) return;
        var tools = (model.Search.IsVisible ? 1 : 0) + (model.Annotations.IsVisible ? 1 : 0) + (model.Timeline.IsVisible ? 1 : 0);
        var narrow = ActualWidth < 850;
        var bottomTools = narrow || ActualWidth - tools * 320 < 400;
        DockPanel.SetDock(HeaderActions, narrow ? Dock.Bottom : Dock.Right);
        HeaderActions.SetResourceReference(MarginProperty, narrow ? "Gap.Top.2" : "Gap.Left.3");
        NavigationActions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ToolsHost.Visibility = tools > 0 ? Visibility.Visible : Visibility.Collapsed;
        DockPanel.SetDock(ToolsHost, bottomTools ? Dock.Bottom : Dock.Right);
        ToolsHost.SetResourceReference(MarginProperty, bottomTools ? "Gap.Top.2" : "Gap.Left.3");
        ToolsPanel.Orientation = bottomTools ? Orientation.Vertical : Orientation.Horizontal;
        ToolsHost.VerticalScrollBarVisibility = bottomTools ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        ToolsHost.MaxHeight = bottomTools ? Math.Max(100, ActualHeight * 0.45) : double.PositiveInfinity;
        FindPanel.Width = bottomTools ? double.NaN : 320;
        MarksPanel.Width = bottomTools ? double.NaN : 290;
        TimePanel.Width = bottomTools ? double.NaN : 310;
        FindPanel.Height = bottomTools ? 320 : double.NaN;
        MarksPanel.Height = bottomTools ? 380 : double.NaN;
        foreach (var panel in new FrameworkElement[] { FindPanel, MarksPanel })
            panel.SetResourceReference(MarginProperty, bottomTools ? "Gap.Bottom.2" : "Gap.Right.2");
    }

    private void OnSearchMatchNavigated(object? sender, EventArgs e)
    {
        _pendingMatch = Model?.Search.SelectedMatch?.Index;
        if (_pendingMatch.HasValue) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ScrollToSelectedMatch);
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogViewerViewModel.IsStructured))
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _ = UpdateViewportAsync());
        if (_pendingMatch.HasValue && e.PropertyName == nameof(LogViewerViewModel.DisplayRows))
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ScrollToSelectedMatch);
    }

    private void ScrollToSelectedMatch()
    {
        if (_pendingMatch is not { } index || Model?.Search.SelectedMatch is not { } match || match.Index != index) return;
        var row = Model.DisplayRows.FirstOrDefault(item => item.Line.Number == match.LineNumber);
        if (row is null || !row.Highlights.Any(span => span.Selected)) return;
        TextScroll.UpdateLayout();
        var structured = Model.IsStructured ? Model.StructuredLines.FirstOrDefault(item => ReferenceEquals(item.Highlight, row)) : null;
        if (Model.IsStructured && structured is null) return;
        var container = structured is not null
            ? StructuredTextRows.ItemContainerGenerator.ContainerFromItem(structured)
            : TextRows.ItemContainerGenerator.ContainerFromItem(row);
        if (container is null || FindTextBlock(container) is not { } block) return;
        var selected = block.Inlines.OfType<Run>().FirstOrDefault(HighlightedText.IsSelected);
        if (selected is null) return;
        var rect = selected.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (rect.IsEmpty) return;
        var columnOffset = Model.IsStructured ? block.TranslatePoint(new Point(0, 0), StructuredTextRows).X : 0;
        if (rect.Left + columnOffset < TextScroll.HorizontalOffset || rect.Right + columnOffset > TextScroll.HorizontalOffset + TextScroll.ViewportWidth)
        {
            TextScroll.ScrollToHorizontalOffset(Math.Max(0, rect.Left + columnOffset - 16));
            TextScroll.UpdateLayout();
        }
        _pendingMatch = null;
    }

    private static TextBlock? FindTextBlock(DependencyObject parent)
    {
        if (parent is TextBlock block && HighlightedText.GetRow(block) is not null) return block;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            if (FindTextBlock(VisualTreeHelper.GetChild(parent, index)) is { } child) return child;
        return null;
    }

    private async void OnViewportLoaded(object sender, RoutedEventArgs e) => await UpdateViewportAsync();
    private async void OnViewportChanged(object sender, SizeChangedEventArgs e) => await UpdateViewportAsync();
    private async void OnTextScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!_restoringScroll && e.HorizontalChange != 0 && ReferenceEquals(Model, _subscribedModel) && Model is { } model)
            model.HorizontalOffset = e.HorizontalOffset;
        if (e.ViewportHeightChange != 0)
            await UpdateViewportAsync();
    }

    private Task UpdateViewportAsync()
    {
        if (RowsHost.ActualHeight <= 0 || GetValue(CodeLineHeightProperty) is not double height || height <= 0 || Model is not { } model)
            return Task.CompletedTask;
        var available = TextScroll?.ViewportHeight > 0 ? Math.Min(RowsHost.ActualHeight, TextScroll.ViewportHeight) : RowsHost.ActualHeight;
        return model.ResizeViewportAsync((int)Math.Floor(available / height) - (model.IsStructured ? 1 : 0));
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (Model is { } model) new ExportWindow(model) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private void OnChooseFields(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        var fields = model.StructuredFields.Concat(StructuredRows.Discover(model.VisibleLines)).Distinct().Take(64).ToArray();
        var list = new ListBox { ItemsSource = fields, SelectionMode = SelectionMode.Multiple, MinHeight = 120, MaxHeight = 400 };
        foreach (var field in model.StructuredFields) list.SelectedItems.Add(field);
        var window = new Window
        {
            Title = Strings.Structured_Fields, Width = 400, SizeToContent = SizeToContent.Height,
            Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        window.SetResourceReference(StyleProperty, "Window.Dialog");
        var button = new Button { Content = Strings.Log_FormatApply, IsDefault = true, Margin = new Thickness(0, 8, 0, 0) };
        button.SetResourceReference(StyleProperty, "Button.Primary");
        button.Click += (_, _) => window.DialogResult = true;
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(list);
        panel.Children.Add(button);
        window.Content = panel;
        if (window.ShowDialog() == true) model.SetStructuredFields(list.SelectedItems.Cast<string>().ToArray());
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
