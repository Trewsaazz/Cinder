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

            var shortcut = Assert.IsType<KeyBinding>(Assert.Single(window.InputBindings));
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
