using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;
using Cinder.App.Features.Annotations;
using Cinder.App.Features.Archives;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Search;
using Cinder.App.Interop;
using Cinder.App.Shell;

namespace Cinder.App.Tests.Features.LogViewer;

public sealed class ArchiveTests
{
    [Fact]
    public async Task GzipMembersAreIndexedSearchedAndFormatChangesReuseTheSnapshot()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-archive-");
        var path = Path.Combine(folder.FullName, "sample.gz");
        var token = TestContext.Current.CancellationToken;
        try
        {
            await using (var file = File.Create(path))
            {
                await using (var gzip = new GZipStream(file, CompressionLevel.Fastest, leaveOpen: true))
                    await gzip.WriteAsync(Encoding.UTF8.GetBytes("2026-03-01 10:00:00 INFO first\n"), token);
                await using (var gzip = new GZipStream(file, CompressionLevel.Fastest, leaveOpen: true))
                {
                    var chunk = new byte[ArchiveLoader.BufferSize];
                    Array.Fill(chunk, (byte)'x');
                    for (var index = 0; index < 32; index++)
                        await gzip.WriteAsync(chunk, token);
                    await gzip.WriteAsync(Encoding.UTF8.GetBytes("needle\n"), token);
                }
            }
            using var shell = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
            await shell.OpenPathAsync(path);
            var document = Assert.IsType<LogViewerViewModel>(shell.Document);
            var staged = document.Source.BackingPath;
            Assert.True(File.Exists(staged));
            Assert.True(document.IsSnapshot);
            Assert.False(document.ToggleFollowCommand.CanExecute(null));
            document.StartFollowing();
            Assert.False(document.IsFollowing);
            Assert.Equal(2UL, document.Progress.LineCount);
            Assert.True(document.VisibleLines[1].IsTruncated);
            document.Search.Query = "needle";
            await document.Search.FindCommand.ExecuteAsync(null);
            Assert.Equal(1UL, document.Search.ResultCount);
            document.EncodingChoice = LogEncoding.Windows1252;
            await document.ApplyFormatCommand.ExecuteAsync(null);
            Assert.NotSame(document, shell.Document);
            Assert.Equal(staged, shell.Document!.Source.BackingPath);
            Assert.True(File.Exists(staged));
            await shell.OpenRecentCommand.ExecuteAsync(path);
            Assert.Single(shell.Documents);
            Assert.Equal([path], shell.RecentFiles);
            shell.CloseDocumentCommand.Execute(null);
            Assert.False(File.Exists(staged));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task ZipMemberSelectionHandlesDuplicateAndUnsafeNamesWithSeparateAnnotations()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-zip-");
        var path = Path.Combine(folder.FullName, "logs.zip");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var outsideName = folder.Name + "-outside.log";
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                archive.CreateEntry("folder/");
                foreach (var text in new[] { "first\n", "second\n" })
                {
                    using var writer = new StreamWriter(archive.CreateEntry("../" + outsideName).Open(), Encoding.Unicode);
                    writer.Write(text);
                }
            }
            var choice = 0;
            var dialogs = new FakeDialogService
            {
                SelectMember = (_, members) =>
                {
                    Assert.Equal(2, members.Count);
                    Assert.Equal([1, 2], members.Select(member => member.Occurrence));
                    return members[choice];
                }
            };
            using var shell = new ShellViewModel(new LogSessionFactory(), dialogs, new FakeRecentFilesStore(), new AnnotationStore(folder.FullName));
            await shell.OpenPathAsync(path);
            var first = shell.Document!;
            Assert.Contains("../" + outsideName, first.Path);
            Assert.Equal("first", first.VisibleLines[0].Text);
            first.Annotations.SelectLine(1);
            first.Annotations.ToggleBookmarkCommand.Execute(null);
            choice = 1;
            await shell.OpenRecentCommand.ExecuteAsync(path);
            var second = shell.Document!;
            Assert.NotSame(first, second);
            Assert.Equal("second", second.VisibleLines[0].Text);
            Assert.Empty(second.Annotations.Lines);
            Assert.Equal(LogEncoding.Auto, second.OpenOptions.Encoding);
            Assert.Equal(2, shell.Documents.Count);
            Assert.NotEqual(first.Source.BackingPath, second.Source.BackingPath);
            await shell.OpenPathAsync(path);
            Assert.Same(second, shell.Document);
            Assert.Equal(2, shell.Documents.Count);
            var firstStage = first.Source.BackingPath;
            var secondStage = second.Source.BackingPath;
            shell.CloseDocumentCommand.Execute(first);
            Assert.False(File.Exists(firstStage));
            choice = 0;
            await shell.OpenPathAsync(path);
            Assert.True(Assert.Single(shell.Document!.Annotations.Lines).Bookmarked);
            shell.CloseDocumentCommand.Execute(second);
            Assert.False(File.Exists(secondStage));
            Assert.False(File.Exists(Path.Combine(folder.Parent!.FullName, outsideName)));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task InvalidAndCancelledArchivesLeaveExistingTabsOpen()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-bad-archive-");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var valid = Path.Combine(folder.FullName, "valid.log");
            await File.WriteAllTextAsync(valid, "existing", token);
            var truncated = Path.Combine(folder.FullName, "truncated.gz");
            using (var gzip = new GZipStream(File.Create(truncated), CompressionLevel.Fastest))
                gzip.Write(Encoding.UTF8.GetBytes("truncated payload"));
            var data = await File.ReadAllBytesAsync(truncated, token);
            await File.WriteAllBytesAsync(truncated, data[..^1], token);
            var badZip = Path.Combine(folder.FullName, "bad.zip");
            var payload = Encoding.UTF8.GetBytes("unique payload for CRC");
            using (var archive = ZipFile.Open(badZip, ZipArchiveMode.Create))
            using (var entry = archive.CreateEntry("sample.log", CompressionLevel.NoCompression).Open())
                entry.Write(payload);
            var zipBytes = await File.ReadAllBytesAsync(badZip, token);
            var offset = zipBytes.AsSpan().IndexOf(payload);
            Assert.True(offset >= 0);
            zipBytes[offset] ^= 1;
            await File.WriteAllBytesAsync(badZip, zipBytes, token);

            using var shell = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
            await shell.OpenPathAsync(valid);
            var original = shell.Document;
            foreach (var bad in new[] { truncated, badZip })
            {
                await shell.OpenPathAsync(bad);
                Assert.Same(original, shell.Document);
                Assert.Contains(Path.GetFileName(bad), shell.ErrorMessage);
                Assert.Single(shell.Documents);
            }
            var cancelled = Path.Combine(folder.FullName, "cancel.gz");
            using (var gzip = new GZipStream(File.Create(cancelled), CompressionLevel.Fastest))
                gzip.Write(new byte[ArchiveLoader.BufferSize * 2]);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ArchiveLoader.PrepareAsync(cancelled,
                (_, members) => members[0], new InlineProgress(_ => cts.Cancel()), cts.Token));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void StagedFileSurvivesUntilInFlightNativeHandleIsReleased()
    {
        var source = LogSource.StageArchive("test.gz", null);
        var path = source.BackingPath;
        SessionHandle? handle = null;
        var reference = false;
        try
        {
            File.WriteAllText(path, "example");
            (handle, _, _) = NativeCore.Open(path, 0, 0);
            handle.OwnBackingLifetime(source.Retain());
            handle.DangerousAddRef(ref reference);
            source.Dispose();
            handle.Dispose();
            Assert.True(File.Exists(path));
            handle.DangerousRelease();
            reference = false;
            Assert.False(File.Exists(path));
        }
        finally
        {
            if (reference) handle!.DangerousRelease();
            handle?.Dispose();
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void MemberDialogReturnsTheSelectedEntry() => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var members = new ArchiveMember[] { new(0, 1, "first.log", 10), new(1, 1, "second.log", 20) };
        var dialog = new ArchiveMemberDialog(@"C:\Logs\bundle.zip", members)
        { ShowActivated = false, Left = -10000, Top = -10000, WindowStartupLocation = WindowStartupLocation.Manual };
        ThemeHost.Apply(dialog.Resources, AppTheme.Forge);
        dialog.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            dialog.MembersList.SelectedIndex = 1;
            dialog.OpenMemberButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Assert.True(dialog.ShowDialog());
        Assert.Same(members[1], dialog.SelectedMember);
        Assert.Empty(errors.Messages);
    });

    private sealed class InlineProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
