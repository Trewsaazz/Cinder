using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;
using Cinder.App.Resources;
using Cinder.App.Interop;

namespace Cinder.App.Tests.Features.LogViewer;

public class LiveTests
{
    [Fact]
    public async Task FollowUpdatesPartialLineAndPauseResumeCatchesUp()
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "first\npartial", token);
            using var file = await new LogSessionFactory().OpenAsync(path, token);
            using var document = new LogViewerViewModel(path, file, "preview");
            await document.ResizeViewportAsync(1);
            await document.IndexAsync();
            document.StartFollowing();
            await WaitUntilAsync(() => document.VisibleLines.LastOrDefault()?.Text == "partial", token);
            await File.AppendAllTextAsync(path, " completed\nlast", token);
            await WaitUntilAsync(() => document.VisibleLines.LastOrDefault()?.Text == "last", token);
            Assert.Equal(3UL, document.Progress.LineCount);
            Assert.Equal(2UL, document.TopLine);
            Assert.Equal((ulong)new FileInfo(path).Length, file.Length);
            document.PauseFollow();
            await File.AppendAllTextAsync(path, " extended", token);
            await Task.Delay(750, token);
            Assert.Equal("last", Assert.Single(document.VisibleLines).Text);
            document.StartFollowing();
            await WaitUntilAsync(() => document.VisibleLines.LastOrDefault()?.Text == "last extended", token);
            await document.MoveByAsync(-1);
            Assert.False(document.IsFollowing);
            Assert.Equal("partial completed", Assert.Single(document.VisibleLines).Text);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task RotationAndTruncationReopenAndContinueFollowing()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "application.log");
        var rotated = Path.Combine(directory, "application.old");
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "first\nsecond\n", token);
            var realFactory = new LogSessionFactory();
            var attempts = 0;
            var factory = new FakeLogSessionFactory
            {
                OpenFormatted = (file, cancellationToken, options) => ++attempts == 2
                    ? Task.FromException<ILogSession>(new CoreException("Temporarily unavailable"))
                    : realFactory.OpenAsync(file, cancellationToken, options)
            };
            using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
            await shell.OpenPathAsync(path);
            var original = shell.Document!;
            original.StartFollowing();
            File.Move(path, rotated);
            await WaitUntilAsync(() => original.FollowStatus == Strings.Live_Waiting, token);
            await File.WriteAllTextAsync(path, "replacement\n", Encoding.Unicode, token);
            await WaitUntilAsync(() => shell.ErrorMessage?.Contains("Temporarily unavailable") == true, token);
            Assert.Same(original, shell.Document);
            await WaitUntilAsync(() => shell.Document != original && shell.Document?.VisibleLines.LastOrDefault()?.Text == "replacement", token);
            var replacement = shell.Document!;
            Assert.True(replacement.IsFollowing);
            Assert.Equal(Strings.Live_Reopened, replacement.FollowWarning);
            await File.WriteAllTextAsync(path, "x\n", Encoding.Unicode, token);
            await WaitUntilAsync(() => shell.Document != replacement && shell.Document?.VisibleLines.LastOrDefault()?.Text == "x", token);
            Assert.True(shell.Document!.IsFollowing);
            await File.AppendAllTextAsync(path, "new line\n", Encoding.Unicode, token);
            await WaitUntilAsync(() => shell.Document.VisibleLines.LastOrDefault()?.Text == "new line", token);
            Assert.Equal(2UL, shell.Document.Progress.LineCount);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(rotated)) File.Delete(rotated);
            Directory.Delete(directory);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken token)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(25, token);
        Assert.True(condition(), "Live state did not update before the deadline.");
    }
}
