using System.IO;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Merge;
using Cinder.App.Features.Timeline;
using Cinder.App.Resources;
using Cinder.App.Shell;

namespace Cinder.App.Tests.Features.LogViewer;

public sealed class MergeTests
{
    [Fact]
    public async Task ExternalSortPreservesUnorderedEventsTiesContinuationsAndUndatedContent()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-merge-test-");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var a = Path.Combine(folder.FullName, "a.log");
            var b = Path.Combine(folder.FullName, "b.log");
            var c = Path.Combine(folder.FullName, "undated.log");
            var longLine = new string('x', 350_000) + "😀-end";
            var aText = "leading A\r\n2026-03-01T10:00:00+02:00 A-tie-1\r\n" + longLine +
                "\r\n2026-03-01 07:00:00Z A-earliest\n2026-03-01 08:00:00 A-tie-2";
            var bText = "2026-03-01 08:00:00Z B-tie-café\ncontinuation B\r\n2026-03-01 09:00:00 B-last\n";
            await File.WriteAllTextAsync(a, aText, Encoding.Unicode, token);
            await File.WriteAllTextAsync(b, bText, CodePagesEncodingProvider.Instance.GetEncoding(1252)!, token);
            await File.WriteAllTextAsync(c, "undated C\r", token);
            using var sourceA = LogSource.Local(a);
            using var sourceB = LogSource.Local(b);
            using var sourceC = LogSource.Local(c);
            var factory = new LogSessionFactory();

            // Validate the new byte offset across the C API in a non-UTF-8 file.
            using (var session = await factory.OpenAsync(a, token))
            using (var cursor = await session.CreateTimestampAsync(token))
            {
                var page = await cursor.StepAsync(token);
                Assert.Equal(2UL, page.Records[0].LineNumber);
                Assert.Equal((ulong)(Encoding.Unicode.GetPreamble().Length + Encoding.Unicode.GetByteCount("leading A\r\n")), page.Records[0].ByteOffset);
            }
            string staged;
            using (var merged = await TimestampMerge.MergeAsync([sourceA, sourceB, sourceC], factory, null, token,
                batchSize: 1, fanIn: 2))
            {
                staged = merged.BackingPath;
                Assert.True(merged.IsMerged);
                var text = await File.ReadAllTextAsync(staged, token);
                var lines = text.Split('\n');
                Assert.StartsWith("2026-03-01 07:00:00Z A-earliest [Source ", lines[0]);
                Assert.Contains("A-tie-1", lines[1]);
                Assert.Equal(longLine, lines[2]);
                Assert.Contains("A-tie-2", lines[3]);
                Assert.Contains("B-tie-café", lines[4]);
                Assert.Equal("continuation B", lines[5]);
                Assert.Contains("B-last", lines[6]);
                Assert.Equal(Strings.Merge_Undated, lines[7]);
                Assert.Contains("1: a.log", lines[8]);
                Assert.Contains(a, merged.PathDetails);
                Assert.Equal("leading A", lines[9]);
                Assert.Contains("3: undated.log", lines[10]);
                Assert.Contains(c, merged.PathDetails);
                Assert.Equal("undated C\r\r", lines[11]);
                using var session = await factory.OpenAsync(staged, token);
                using var cursor = await session.CreateTimestampAsync(token);
                var timestamps = new List<TimestampRecord>();
                TimestampPage page;
                do
                {
                    page = await cursor.StepAsync(token);
                    timestamps.AddRange(page.Records);
                } while (!page.IsComplete);
                Assert.Equal(5, timestamps.Count);
                Assert.Equal(timestamps.Select(row => row.UnixMicros).Order(), timestamps.Select(row => row.UnixMicros));
            }
            Assert.False(File.Exists(staged));
            Assert.Equal(aText, await File.ReadAllTextAsync(a, Encoding.Unicode, token));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task DefaultSortSpillsOnLargeUnorderedInput()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-merge-spill-");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var a = Path.Combine(folder.FullName, "large.log");
            var b = Path.Combine(folder.FullName, "other.log");
            var count = TimestampMerge.BatchSize + 4096;
            var start = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
            var payload = new string('x', 100);
            using (var writer = new StreamWriter(a, false, new UTF8Encoding(false)))
                for (var index = count - 1; index >= 0; index--)
                {
                    token.ThrowIfCancellationRequested();
                    writer.WriteLine($"{start.AddSeconds(index).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}Z event-{index} {payload}");
                }
            Assert.True(new FileInfo(a).Length > 8 * 1024 * 1024);
            await File.WriteAllTextAsync(b, "2026-03-01 00:00:00Z secondary\n", token);
            using var sourceA = LogSource.Local(a);
            using var sourceB = LogSource.Local(b);
            using var merged = await TimestampMerge.MergeAsync([sourceA, sourceB], new LogSessionFactory(), null, token);
            var indexRead = 0;
            foreach (var line in File.ReadLines(merged.BackingPath))
            {
                if (indexRead == 0) Assert.Contains("event-0 ", line);
                else if (indexRead == 1) Assert.Contains("secondary", line);
                else Assert.Contains($"event-{indexRead - 1} ", line);
                indexRead++;
            }
            Assert.Equal(count + 1, indexRead);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task MergeCommandHandlesCompressedInputsAndOpensSearchableStaticTab()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-merge-archive-test-");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var regular = Path.Combine(folder.FullName, "local.log");
            var gzipPath = Path.Combine(folder.FullName, "other.gz");
            var zipPath = Path.Combine(folder.FullName, "bundle.zip");
            await File.WriteAllTextAsync(regular, "2026-03-01 10:00:00 INFO local\n", token);
            using (var gzip = new GZipStream(File.Create(gzipPath), CompressionLevel.Fastest))
                gzip.Write(Encoding.UTF8.GetBytes("2026-03-01 09:00:00 WARN gzip\n"));
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("nested/entry.log").Open(), Encoding.Unicode))
                writer.Write("2026-03-01 08:00:00 ERROR zip\n");
            var dialogs = new FakeDialogService { SelectedFiles = [regular, gzipPath, zipPath] };
            using var shell = new ShellViewModel(new LogSessionFactory(), dialogs, new FakeRecentFilesStore(), new Cinder.App.Features.Annotations.AnnotationStore(folder.FullName));
            await shell.OpenPathAsync(regular);
            var original = shell.Document;
            await shell.MergeFilesCommand.ExecuteAsync(null);
            var document = Assert.IsType<LogViewerViewModel>(shell.Document);
            Assert.Equal(2, shell.Documents.Count);
            Assert.Same(original, shell.Documents[0]);
            Assert.True(document.Source.IsMerged);
            Assert.True(document.IsSnapshot);
            Assert.False(document.CanFollow);
            Assert.False(document.CanChangeFormat);
            Assert.Equal(3UL, document.Progress.LineCount);
            Assert.Contains("ERROR zip", document.VisibleLines[0].Text);
            Assert.Contains("nested/entry.log", document.VisibleLines[0].Text);
            Assert.Contains("WARN gzip", document.VisibleLines[1].Text);
            Assert.Contains("INFO local", document.VisibleLines[2].Text);
            document.Search.Query = "WARN";
            await document.Search.FindCommand.ExecuteAsync(null);
            Assert.Equal(1UL, document.Search.ResultCount);
            document.Annotations.SelectLine(1);
            document.Annotations.ToggleBookmarkCommand.Execute(null);
            Assert.NotEmpty(document.Annotations.Lines);
            Assert.Empty(Directory.GetFiles(folder.FullName, "*.json"));
            Assert.Single(shell.RecentFiles);
            var staged = document.Source.BackingPath;
            shell.CloseDocumentCommand.Execute(null);
            Assert.False(File.Exists(staged));
            Assert.Same(original, shell.Document);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task CancellationAndInvalidSelectionKeepOpenTabs()
    {
        var folder = Directory.CreateTempSubdirectory("cinder-merge-cancel-test-");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var a = Path.Combine(folder.FullName, "a.log");
            var b = Path.Combine(folder.FullName, "b.log");
            await File.WriteAllTextAsync(a, "2026-03-01 08:00:00 A\n", token);
            await File.WriteAllTextAsync(b, "2026-03-01 09:00:00 B\n", token);
            using var sourceA = LogSource.Local(a);
            using var sourceB = LogSource.Local(b);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                TimestampMerge.MergeAsync([sourceA, sourceB], new LogSessionFactory(),
                    new InlineProgress(message =>
                    {
                        if (message.StartsWith("Writing merged log", StringComparison.Ordinal)) cts.Cancel();
                    }), cts.Token, batchSize: 1, fanIn: 2));

            using var shell = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
            await shell.OpenPathAsync(a);
            var original = shell.Document;
            await shell.MergePathsAsync([a, a]);
            Assert.Equal(Strings.Merge_SelectTwo, shell.ErrorMessage);
            await shell.MergePathsAsync([a, Path.Combine(folder.FullName, "missing.log")]);
            Assert.NotNull(shell.ErrorMessage);
            Assert.Single(shell.Documents);
            Assert.Same(original, shell.Document);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task CancelMergeCommandDisposesIndependentSessionsWithoutClosingExistingLog()
    {
        var waiting = new FakeTimestampSession([]);
        var first = new FakeLogSession { OpenTimestamp = _ => Task.FromResult<ITimestampSession>(waiting) };
        var second = new FakeLogSession();
        var factory = new FakeLogSessionFactory
        {
            Open = (path, _) => Task.FromResult<ILogSession>(path.EndsWith("a.log") ? first :
                path.EndsWith("b.log") ? second : new FakeLogSession("current")),
        };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        await shell.OpenPathAsync("current.log");
        var current = shell.Document;
        var merging = shell.MergePathsAsync(["a.log", "b.log"]);
        await waiting.Waiting.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.True(shell.IsOpening);
        Assert.True(shell.CancelOpenCommand.CanExecute(null));
        shell.CancelOpenCommand.Execute(null);
        await merging;
        Assert.False(shell.IsOpening);
        Assert.True(first.IsDisposed);
        Assert.True(second.IsDisposed);
        Assert.True(waiting.IsDisposed);
        Assert.Single(shell.Documents);
        Assert.Same(current, shell.Document);
    }

    private sealed class InlineProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
