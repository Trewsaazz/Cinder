using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Filters;
using Cinder.App.Shell;
using Cinder.App.Tests.Support;

namespace Cinder.App.Tests.Features.LogViewer;

public sealed class ReleaseFeatureTests
{
    [Fact]
    public void StructuredRowsDiscoverFieldsAndKeepMalformedAndLongRows()
    {
        LogLine[] lines = [new(1, """{"level":"info","message":"hello","count":3}""", false),
            new(2, "malformed", false), new(3, """{"ignored":1}""", true)];
        var fields = StructuredRows.Discover(lines);
        Assert.Equal(["level", "message", "count"], fields);
        Assert.Equal(["info", "hello", "3"], StructuredRows.Project(lines[0], fields).Cells);
        Assert.Equal("malformed", StructuredRows.Project(lines[1], fields).Raw);
        Assert.All(StructuredRows.Project(lines[2], fields).Cells, value => Assert.Empty(value));
    }

    [Fact]
    public async Task ExportStreamsLongUtf16LinesAndCopiesAnExactRange()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "source.log");
        var result = Path.Combine(folder.Path, "export.log");
        var longLine = string.Concat(Enumerable.Repeat("x😀é", 15000));
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(path, "first\r\n" + longLine + "\r\nlast", Encoding.Unicode, token);
        using var doc = new LogViewerViewModel(path, await new LogSessionFactory().OpenAsync(path, token), "");
        await doc.IndexAsync();
        await doc.ExportAsync(result, 2, 3, false, new Progress<double>(), token);
        Assert.Equal(longLine + "\nlast\n", await File.ReadAllTextAsync(result, token));
        var excerpt = await doc.ExcerptAsync(3, 3, token);
        Assert.EndsWith("last\n", excerpt);
        Assert.DoesNotContain("first\n", excerpt);
        await Assert.ThrowsAsync<IOException>(() => doc.ExportAsync(path, 1, 1, false, new Progress<double>(), token));
    }

    [Fact]
    public async Task SessionRoundTripRestoresSplitAndFilterWithMissingPathsReported()
    {
        using var folder = new TempFolder();
        var first = Path.Combine(folder.Path, "one.log");
        var second = Path.Combine(folder.Path, "two.log");
        var missing = Path.Combine(folder.Path, "missing.log");
        var sessionPath = Path.Combine(folder.Path, "session.cinder-session");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(first, "one\nkeep\n", token);
        await File.WriteAllTextAsync(second, "two\n", token);
        using var original = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
        await original.OpenPathsAsync([first, second]);
        var tab = original.Documents[0];
        await tab.Filter.RestoreAsync(new SavedFilter("keep", false, false, false), token);
        original.SelectDocument(tab);
        original.ToggleSplitCommand.Execute(null);
        var saved = original.CaptureSession();
        saved = saved with { Tabs = [.. saved.Tabs, new(missing, null, default, 0, 0, null, null)] };
        SessionFile.Save(sessionPath, saved);
        using var restored = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
        await restored.RestoreSessionAsync(SessionFile.Load<SavedSession>(sessionPath));
        Assert.Equal(2, restored.Documents.Count);
        Assert.True(restored.HasSplit);
        Assert.Equal(first, restored.LeftDocument!.Source.OriginalPath);
        Assert.Equal(1UL, restored.LeftDocument.Filter.Count);
        Assert.Contains(missing, restored.ErrorMessage);
    }

    [Fact]
    public async Task FilteredExportKeepsOriginalOrderAndCancellationKeepsDestination()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "test.log");
        var target = Path.Combine(folder.Path, "selected.log");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(path, "keep first\nskip\nkeep third\n", token);
        using var model = new LogViewerViewModel(path, await new LogSessionFactory().OpenAsync(path, token), "");
        await model.IndexAsync();
        await model.Filter.RestoreAsync(new("keep", false, false, false), token);
        await model.ExportAsync(target, 1, 2, true, new Progress<double>(), token);
        Assert.Equal("keep first\nkeep third\n", await File.ReadAllTextAsync(target, token));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            model.ExportAsync(target, 1, 2, true, new Progress<double>(), cancelled.Token));
        Assert.Equal("keep first\nkeep third\n", await File.ReadAllTextAsync(target, token));
        Assert.Empty(Directory.GetFiles(folder.Path, "*.tmp"));
    }

    private sealed class TempFolder : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("cinder-release-tests-");
        public string Path => _folder.FullName;
        public void Dispose() => _folder.Delete(recursive: true);
    }
}
