using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cinder.App.Features.LogViewer;
using Cinder.App.Resources;
using Cinder.App.Shell;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Features.LogViewer;

public class MultipleFileTests
{
    [Fact]
    public async Task MultiOpenSelectSplitAndCloseKeepIndependentDocuments()
    {
        var sessions = new Dictionary<string, FakeLogSession>(StringComparer.OrdinalIgnoreCase);
        var factory = new FakeLogSessionFactory
        {
            Open = (path, _) =>
            {
                var session = new FakeLogSession(string.Join('\n', Enumerable.Range(1, 200).Select(i => $"{Path.GetFileName(path)} {i}")));
                sessions.Add(path, session);
                return Task.FromResult<ILogSession>(session);
            }
        };
        var dialog = new FakeDialogService { SelectedFiles = ["first.log", "second.log", "third.log"] };
        using var shell = new ShellViewModel(factory, dialog, new FakeRecentFilesStore());
        await shell.OpenFileCommand.ExecuteAsync(null);
        Assert.Equal(3, shell.Documents.Count);
        var first = shell.Documents[0];
        var second = shell.Documents[1];
        var third = shell.Documents[2];
        Assert.Same(third, shell.Document);
        await first.NavigateAsync(70);
        first.Search.Query = "first";
        second.Search.Query = "second";
        await shell.OpenPathAsync("FIRST.LOG");
        Assert.Same(first, shell.Document);
        Assert.Equal(3, sessions.Count);
        Assert.Equal(70UL, first.TopLine);
        Assert.Equal("first", first.Search.Query);

        shell.ToggleSplitCommand.Execute(null);
        Assert.Same(first, shell.LeftDocument);
        Assert.Same(third, shell.RightDocument);
        Assert.False(shell.ShowRecentFiles);
        shell.SelectDocument(third);
        Assert.True(shell.IsRightActive);
        shell.SelectDocument(second);
        Assert.Same(first, shell.LeftDocument);
        Assert.Same(second, shell.RightDocument);
        Assert.Equal("second", shell.Document!.Search.Query);
        shell.FindCommand.Execute(null);
        Assert.True(second.Search.IsVisible);
        Assert.False(first.Search.IsVisible);
        shell.CloseDocumentCommand.Execute(third);
        Assert.True(sessions[third.Path].IsDisposed);
        Assert.True(shell.HasSplit);
        shell.CloseDocumentCommand.Execute(null);
        Assert.True(sessions[second.Path].IsDisposed);
        Assert.False(shell.HasSplit);
        Assert.True(shell.ShowRecentFiles);
        Assert.Same(first, shell.Document);
        shell.CloseDocumentCommand.Execute(null);
        Assert.True(sessions[first.Path].IsDisposed);
        Assert.Empty(shell.Documents);
        Assert.False(shell.HasDocument);
        Assert.False(shell.ToggleSplitCommand.CanExecute(null));
    }

    [Fact]
    public async Task FailedPathInMultiOpenDoesNotDiscardOtherTabs()
    {
        var factory = new FakeLogSessionFactory
        {
            Open = (path, _) => path.EndsWith("bad.log")
                ? Task.FromException<ILogSession>(new Cinder.App.Interop.CoreException("Access denied"))
                : Task.FromResult<ILogSession>(new FakeLogSession()),
        };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        await shell.OpenPathsAsync(["first.log", "bad.log", "last.log"]);
        Assert.Equal(["first.log", "last.log"], shell.Documents.Select(document => document.Name));
        Assert.Contains("bad.log", shell.ErrorMessage);
        Assert.Contains("Access denied", shell.ErrorMessage);
        Assert.Equal("last.log", shell.Document!.Name);
        Assert.Equal(2, shell.RecentFiles.Count);
    }

    [Fact]
    public async Task MultiOpenDoesNotWaitForOneIndexBeforeOpeningAnother()
    {
        var firstIndex = new TaskCompletionSource<IndexProgress>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new FakeLogSession { NextIndex = token => firstIndex.Task.WaitAsync(token) };
        var second = new FakeLogSession("second");
        var factory = new FakeLogSessionFactory { Open = (path, _) => Task.FromResult<ILogSession>(path.EndsWith("first.log") ? first : second) };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        var opening = shell.OpenPathsAsync(["first.log", "second.log"]);
        Assert.False(opening.IsCompleted);
        Assert.Equal(2, shell.Documents.Count);
        Assert.True(shell.Documents[0].IsIndexing);
        Assert.Equal("second", shell.Document!.VisibleLines[0].Text);
        shell.CloseDocumentCommand.Execute(shell.Documents[0]);
        await opening;
        Assert.True(first.IsDisposed);
        Assert.False(second.IsDisposed);
    }

    [Fact]
    public async Task FormatReplacementTargetsInactiveTabAndLateResultCannotReopenClosedTab()
    {
        var original = new FakeLogSession();
        var other = new FakeLogSession("other");
        var replacement = new FakeLogSession("replacement") { Options = new(LogEncoding.Utf16Le, LogLineMode.Auto) };
        var factory = new FakeLogSessionFactory
        {
            Open = (path, _) => Task.FromResult<ILogSession>(path.EndsWith("first.log") ? original : other),
        };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        await shell.OpenPathsAsync(["first.log", "other.log"]);
        var first = shell.Documents[0];
        var active = shell.Document!;
        // Split with the other file active on the left and the originating file on the right.
        shell.ToggleSplitCommand.Execute(null);
        Assert.Same(first, shell.RightDocument);
        factory.OpenFormatted = (_, _, _) => Task.FromResult<ILogSession>(replacement);
        first.EncodingChoice = LogEncoding.Utf16Le;
        await first.ApplyFormatCommand.ExecuteAsync(null);
        Assert.True(original.IsDisposed);
        Assert.Same(active, shell.Document);
        var replaced = shell.Documents[0];
        Assert.Same(replaced, shell.RightDocument);
        Assert.Equal("replacement", replaced.VisibleLines[0].Text);

        var pending = new TaskCompletionSource<ILogSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new FakeLogSession("late");
        factory.OpenFormatted = (_, _, _) => pending.Task;
        replaced.EncodingChoice = LogEncoding.Windows1252;
        var changing = replaced.ApplyFormatCommand.ExecuteAsync(null);
        shell.CloseDocumentCommand.Execute(replaced);
        pending.SetResult(late);
        await changing;
        Assert.True(replacement.IsDisposed);
        Assert.True(late.IsDisposed);
        Assert.Single(shell.Documents);
        Assert.Same(active, shell.Document);
        Assert.False(shell.HasSplit);
    }

    [Fact]
    public async Task InactiveRotationDoesNotReplaceTheSelectedLog()
    {
        var token = TestContext.Current.CancellationToken;
        var rotating = Path.GetTempFileName();
        var rotated = rotating + ".old";
        var other = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(rotating, "old log\n", token);
            await File.WriteAllTextAsync(other, "unrelated\n", token);
            using var shell = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
            await shell.OpenPathsAsync([rotating, other]);
            var original = shell.Documents[0];
            var active = shell.Document;
            original.StartFollowing();
            File.Move(rotating, rotated);
            await File.WriteAllTextAsync(rotating, "new\n", token);
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while ((ReferenceEquals(shell.Documents[0], original) || shell.Documents[0].VisibleLines.FirstOrDefault()?.Text != "new")
                && DateTime.UtcNow < deadline)
                await Task.Delay(25, token);
            var replacement = shell.Documents[0];
            Assert.NotSame(original, replacement);
            Assert.Equal("new", replacement.VisibleLines[0].Text);
            Assert.Equal(Strings.Live_Reopened, replacement.FollowWarning);
            Assert.Same(active, shell.Document);
            Assert.True(replacement.IsFollowing);
        }
        finally
        {
            File.Delete(rotating);
            File.Delete(rotated);
            File.Delete(other);
        }
    }

    [Fact]
    public void TabSelectionPaneFocusCloseShortcutAndHorizontalScrollAreWired() => Sta.Run(() =>
    {
        using var bindingErrors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var factory = new FakeLogSessionFactory { Open = (_, _) => Task.FromResult<ILogSession>(new FakeLogSession(new string('x', 5000) + "\nshort")) };
        var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(window.Resources, AppTheme.Forge);
        try
        {
            window.Show();
            window.OpenDroppedFileAsync(new DataObject(DataFormats.FileDrop, new[] { "one.log", "two.log", "three.log" })).GetAwaiter().GetResult();
            PumpLayout(window);
            var first = shell.Documents[0];
            var second = shell.Documents[1];
            Assert.Equal(3, window.DocumentTabs.Items.Count);
            window.DocumentTabs.SetCurrentValue(Selector.SelectedItemProperty, first);
            PumpLayout(window);
            Assert.Same(first, shell.Document);
            var text = Assert.IsType<ScrollViewer>(FindViewer(window.LeftPane)!.FindName("TextScroll"));
            text.ScrollToHorizontalOffset(300);
            PumpLayout(window);
            Assert.True(text.HorizontalOffset > 0);
            var offset = text.HorizontalOffset;
            window.DocumentTabs.SetCurrentValue(Selector.SelectedItemProperty, second);
            PumpLayout(window);
            window.DocumentTabs.SetCurrentValue(Selector.SelectedItemProperty, first);
            PumpLayout(window);
            text = Assert.IsType<ScrollViewer>(FindViewer(window.LeftPane)!.FindName("TextScroll"));
            Assert.Equal(offset, text.HorizontalOffset);

            shell.ToggleSplitCommand.Execute(null);
            PumpLayout(window);
            Assert.True(window.LeftPane.ActualWidth > 200);
            Assert.True(window.RightPane.ActualWidth > 200);
            var originalWidth = window.LeftPane.ActualWidth;
            window.DocumentSplitter.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Left)
            { RoutedEvent = Keyboard.KeyDownEvent });
            PumpLayout(window);
            Assert.True(window.LeftPane.ActualWidth < originalWidth);
            Assert.Same(first, shell.LeftDocument);
            var right = shell.RightDocument!;
            Assert.Same(right, window.RightPane.Content);
            window.RightPane.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseDownEvent });
            Assert.Same(right, shell.Document);
            Assert.Same(right, window.DocumentTabs.SelectedItem);
            var find = Assert.Single(window.InputBindings.OfType<KeyBinding>(), binding => binding.Key == Key.F);
            find.Command.Execute(null);
            Assert.True(right.Search.IsVisible);
            Assert.False(first.Search.IsVisible);
            var close = Assert.Single(window.InputBindings.OfType<KeyBinding>(), binding => binding.Key == Key.W);
            close.Command.Execute(null);
            Assert.False(shell.HasSplit);
            Assert.Same(first, shell.Document);
            Assert.Equal(2, window.DocumentTabs.Items.Count);
            Assert.Same(first, window.DocumentTabs.SelectedItem);
            var tab = Assert.IsType<TabItem>(window.DocumentTabs.ItemContainerGenerator.ContainerFromItem(second));
            var closeTab = Assert.IsType<Button>(FindCloseButton(tab));
            Assert.Same(second, closeTab.CommandParameter);
            closeTab.Command.Execute(closeTab.CommandParameter);
            PumpLayout(window);
            Assert.Single(shell.Documents);
            Assert.Same(first, shell.Document);
            Assert.True(bindingErrors.Messages.Count == 0, string.Join(Environment.NewLine, bindingErrors.Messages));
        }
        finally { window.Close(); }
    });

    [Fact]
    public async Task ShutdownWaitsForCancelledPreparationAndDisposesTheLateSession()
    {
        var pending = new TaskCompletionSource<ILogSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factory = new FakeLogSessionFactory { Open = (_, _) => pending.Task };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        var opening = shell.OpenPathAsync("pending.log");
        Assert.True(shell.HasPendingPreparations);
        var closing = shell.CancelPreparationsAsync();
        Assert.False(closing.IsCompleted);
        var late = new FakeLogSession();
        pending.SetResult(late);
        await closing;
        await opening;
        Assert.False(shell.HasPendingPreparations);
        Assert.True(late.IsDisposed);
        Assert.Empty(shell.Documents);
    }

    private static void PumpLayout(Window window)
    {
        window.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    private static Button? FindCloseButton(DependencyObject root)
    {
        if (root is Button button && Equals(button.ToolTip, Strings.Log_CloseTab)) return button;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            if (FindCloseButton(VisualTreeHelper.GetChild(root, index)) is { } child) return child;
        return null;
    }

    private static LogViewerView? FindViewer(DependencyObject root)
    {
        if (root is LogViewerView view) return view;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            if (FindViewer(VisualTreeHelper.GetChild(root, index)) is { } child) return child;
        return null;
    }
}
