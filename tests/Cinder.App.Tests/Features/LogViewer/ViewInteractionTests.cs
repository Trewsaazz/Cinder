using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;
using Cinder.App.Features.Search;
using System.Windows.Documents;

namespace Cinder.App.Tests.Features.LogViewer;

public class ViewInteractionTests
{
    [Fact]
    public void WindowOpenDropAndViewportCommandsAreWired() => Sta.Run(() =>
    {
        var factory = new FakeLogSessionFactory
        {
            Open = (_, _) => Task.FromResult<ILogSession>(new FakeLogSession(string.Join('\n', Enumerable.Range(1, 200).Select(i => $"line {i}")))),
        };
        var dialog = new FakeDialogService { Selected = "dialog.log" };
        var shell = new ShellViewModel(factory, dialog, new FakeRecentFilesStore());
        using var errors = new BindingErrors();
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, AppTheme.Forge);
            window.Show();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);

            var shortcut = Assert.Single(window.InputBindings.OfType<KeyBinding>(), binding => binding.Key == Key.O);
            Assert.Same(shell.OpenFileCommand, shortcut.Command);
            shortcut.Command.Execute(null);
            Assert.Equal("dialog.log", shell.Document!.Name);

            var data = new DataObject(DataFormats.FileDrop, new[] { "dropped.log" });
            window.OpenDroppedFileAsync(data).GetAwaiter().GetResult();
            Assert.Equal("dropped.log", shell.Document!.Name);
            window.OpenPathAsync("argument.log").GetAwaiter().GetResult();
            Assert.Equal("argument.log", shell.Document!.Name);

            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);
            var view = FindView(window) ?? throw new InvalidOperationException("Log view was not created");
            var scrollbar = Assert.IsType<ScrollBar>(view.FindName("LineScrollBar"));
            scrollbar.RaiseEvent(new ScrollEventArgs(ScrollEventType.ThumbPosition, scrollbar.Maximum) { RoutedEvent = ScrollBar.ScrollEvent });
            Assert.Equal(200UL, shell.Document.VisibleLines[^1].Number);
            var rows = Assert.IsAssignableFrom<UIElement>(view.FindName("RowsHost"));
            rows.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Home)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert.Equal(1UL, shell.Document.VisibleLines[0].Number);
            Assert.Empty(errors.Messages);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void HorizontalScrollAndLongLinePortionsAreWired() => Sta.Run(() =>
    {
        var factory = new FakeLogSessionFactory { Open = (_, _) => Task.FromResult<ILogSession>(new FakeLogSession(new string('x', 20000) + "END\nshort")) };
        var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        using var errors = new BindingErrors();
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, AppTheme.Forge);
            window.Show();
            window.OpenPathAsync("long.log").GetAwaiter().GetResult();
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);
            var view = FindView(window) ?? throw new InvalidOperationException("Log view was not created");
            var text = Assert.IsType<ScrollViewer>(view.FindName("TextScroll"));
            Assert.True(text.ScrollableWidth > 0);
            text.ScrollToHorizontalOffset(text.ScrollableWidth);
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);
            Assert.True(text.HorizontalOffset > 0);
            var position = Assert.IsType<ScrollBar>(view.FindName("SliceScrollBar"));
            position.RaiseEvent(new ScrollEventArgs(ScrollEventType.ThumbPosition, 20000) { RoutedEvent = ScrollBar.ScrollEvent });
            Assert.Equal("END", shell.Document!.VisibleLines[0].Text);
            Assert.Empty(errors.Messages);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(860, 480)]
    public void FindShortcutResultsAndHighlightedRunsAreWired(double width, double height) => Sta.Run(() =>
    {
        var matches = new SearchMatch[] { new(0, 1, 0, 5, "error"), new(1, 1, 6, 5, "error"), new(2, 2, 0, 5, "error") };
        var cursor = new FakeSearchSession(matches);
        var session = new FakeLogSession("error error\nerror") { OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor) };
        var factory = new FakeLogSessionFactory { Open = (_, _) => Task.FromResult<ILogSession>(session) };
        var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        using var errors = new BindingErrors();
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000, Width = width, Height = height };
        try
        {
            ThemeHost.Apply(window.Resources, AppTheme.Forge);
            window.Show();
            window.OpenPathAsync("search.log").GetAwaiter().GetResult();
            var shortcut = Assert.Single(window.InputBindings.OfType<KeyBinding>(), binding => binding.Key == Key.F);
            Assert.Same(shell.FindCommand, shortcut.Command);
            shortcut.Command.Execute(null);
            var document = shell.Document!;
            Assert.True(document.Search.IsVisible);
            document.Search.Query = "error";
            document.Search.FindCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            Assert.Equal(3UL, document.Search.ResultCount);
            Assert.Equal(2, document.DisplayRows[0].Highlights.Count);
            var view = FindView(window) ?? throw new InvalidOperationException("Log view was not created");
            var textRows = Assert.IsType<ItemsControl>(view.FindName("TextRows"));
            var presenter = textRows.ItemContainerGenerator.ContainerFromIndex(0)!;
            var text = FindText(presenter) ?? throw new InvalidOperationException("Highlighted text was not rendered");
            Assert.Equal(2, text.Inlines.OfType<Run>().Count(run => run.Background is not null));
            Assert.Single(text.Inlines.OfType<Run>(), HighlightedText.IsSelected);
            var panel = Assert.IsType<SearchView>(view.FindName("FindPanel"));
            var results = Assert.IsType<ItemsControl>(panel.FindName("ResultList"));
            // The result page depends on the window size and DPI. Scroll to the last result
            // when the narrow Find panel cannot show all three matches at once.
            if (!document.Search.Results.Any(match => match.Index == 2))
            {
                var resultScroll = Assert.IsType<ScrollBar>(panel.FindName("ResultScrollBar"));
                resultScroll.RaiseEvent(new ScrollEventArgs(ScrollEventType.ThumbPosition, resultScroll.Maximum)
                { RoutedEvent = ScrollBar.ScrollEvent });
            }
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            var target = Assert.Single(document.Search.Results, match => match.Index == 2);
            var resultContainer = Assert.IsAssignableFrom<DependencyObject>(results.ItemContainerGenerator.ContainerFromItem(target));
            var resultButton = FindButton(resultContainer) ?? throw new InvalidOperationException("Result was not rendered");
            resultButton.BringIntoView();
            resultButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2UL, document.Search.SelectedMatch!.LineNumber);
            Assert.True(document.DisplayRows.Single(row => row.Line.Number == 2).Highlights.Single().Selected);
            document.Search.Query = "different";
            Assert.All(document.DisplayRows, row => Assert.Empty(row.Highlights));
            Assert.Empty(errors.Messages);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void SelectedMatchScrollsHorizontallyIntoView() => Sta.Run(() =>
    {
        var cursor = new FakeSearchSession([new(0, 1, 4000, 5, "error")]);
        var session = new FakeLogSession(new string('x', 4000) + "error") { OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor) };
        var factory = new FakeLogSessionFactory { Open = (_, _) => Task.FromResult<ILogSession>(session) };
        var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, AppTheme.Forge);
            window.Show();
            window.OpenPathAsync("wide.log").GetAwaiter().GetResult();
            var search = shell.Document!.Search;
            search.Show();
            search.Query = "error";
            search.FindCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            var view = FindView(window) ?? throw new InvalidOperationException("Log view was not created");
            var scroll = Assert.IsType<ScrollViewer>(view.FindName("TextScroll"));
            var rows = Assert.IsType<ItemsControl>(view.FindName("TextRows"));
            var text = FindText(rows.ItemContainerGenerator.ContainerFromIndex(0)!)!;
            var run = Assert.Single(text.Inlines.OfType<Run>(), HighlightedText.IsSelected);
            var rect = run.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            Assert.True(scroll.HorizontalOffset > 0,
                $"Scroll offset={scroll.HorizontalOffset}, width={scroll.ScrollableWidth}, viewport={scroll.ViewportWidth}, selected rect={rect}");
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ClickingGutterSelectsOriginalLineForAnnotation() => Sta.Run(() =>
    {
        var shell = new ShellViewModel(new FakeLogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
        using var errors = new BindingErrors();
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, AppTheme.Forge);
            window.Show();
            window.OpenPathAsync("marks.log").GetAwaiter().GetResult();
            window.UpdateLayout();
            var view = FindView(window) ?? throw new InvalidOperationException("Log view was not created");
            var gutter = Assert.IsType<ItemsControl>(view.FindName("GutterRows"));
            var container = gutter.ItemContainerGenerator.ContainerFromIndex(1);
            var text = FindText(container!) ?? throw new InvalidOperationException("Gutter row not realised");
            var grid = Assert.IsType<Grid>(VisualTreeHelper.GetParent(text));
            grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            var document = shell.Document!;
            Assert.True(document.Annotations.IsVisible);
            Assert.Equal(2UL, document.Annotations.SelectedLine);
            document.Annotations.ToggleBookmarkCommand.Execute(null);
            Assert.True(document.DisplayRows[1].Annotation!.Bookmarked);
            Assert.Empty(errors.Messages);
        }
        finally { window.Close(); }
    });

    private static TextBlock? FindText(DependencyObject parent)
    {
        if (parent is TextBlock block) return block;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            if (FindText(VisualTreeHelper.GetChild(parent, index)) is { } found) return found;
        return null;
    }

    private static Button? FindButton(DependencyObject parent)
    {
        if (parent is Button button) return button;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            if (FindButton(VisualTreeHelper.GetChild(parent, index)) is { } found) return found;
        return null;
    }

    private static LogViewerView? FindView(DependencyObject parent)
    {
        if (parent is LogViewerView view) return view;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            if (FindView(VisualTreeHelper.GetChild(parent, index)) is { } found)
                return found;
        }
        return null;
    }
}
