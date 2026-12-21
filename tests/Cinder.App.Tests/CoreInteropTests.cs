using Cinder.App.Interop;
using Cinder.App.Features.LogViewer;
using System.IO;

namespace Cinder.App.Tests;

// Proves the Rust DLL is built, copied beside the test executable and callable through the C API.
public class CoreInteropTests
{
    [Fact]
    public void TheCoreDll_ReportsTheAbiVersionTheAppExpects() =>
        Assert.Equal(NativeCore.ExpectedAbiVersion, NativeCore.AbiVersion());

    [Fact]
    public async Task OpenAndPreview_ReadsARealFileAndReleasesIt()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "first\r\nsecond\n", TestContext.Current.CancellationToken);
            using (var session = await new LogSessionFactory().OpenAsync(path, TestContext.Current.CancellationToken))
            {
                Assert.Equal(14UL, session.Length);
                Assert.Equal("first\r\nsecond\n", await session.ReadPreviewAsync(TestContext.Current.CancellationToken));
            }
            using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Open_MissingFileReturnsCoreException()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".log");
        var exception = await Assert.ThrowsAsync<CoreException>(() => new LogSessionFactory().OpenAsync(path, TestContext.Current.CancellationToken));
        Assert.False(string.IsNullOrWhiteSpace(exception.Message));
    }

    [Fact]
    public async Task Preview_IsBoundedAndEmptyFilesOpen()
    {
        var path = Path.GetTempFileName();
        try
        {
            var factory = new LogSessionFactory();
            using (var empty = await factory.OpenAsync(path, TestContext.Current.CancellationToken))
            {
                Assert.Equal(0UL, empty.Length);
                Assert.Empty(await empty.ReadPreviewAsync(TestContext.Current.CancellationToken));
            }
            await File.WriteAllTextAsync(path, new string('a', LogSession.PreviewBytes * 2), TestContext.Current.CancellationToken);
            using var large = await factory.OpenAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(LogSession.PreviewBytes, (await large.ReadPreviewAsync(TestContext.Current.CancellationToken)).Length);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task IndexAndReadLines_ThroughInterop()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "first\r\n" + new string('a', 2 * 1024 * 1024) + "\nlast", TestContext.Current.CancellationToken);
            using var session = await new LogSessionFactory().OpenAsync(path, TestContext.Current.CancellationToken);
            var progress = await session.IndexNextAsync(TestContext.Current.CancellationToken);
            Assert.False(progress.IsComplete);
            Assert.Equal(1UL, progress.LineCount);
            Assert.Equal("first", (await session.ReadLinesAsync(0, 1, TestContext.Current.CancellationToken))[0].Text);
            do { progress = await session.IndexNextAsync(TestContext.Current.CancellationToken); } while (!progress.IsComplete);
            Assert.Equal(session.Length, progress.BytesScanned);
            Assert.Equal(3UL, progress.LineCount);
            var lines = await session.ReadLinesAsync(1, 2, TestContext.Current.CancellationToken);
            Assert.True(lines[0].IsTruncated);
            Assert.Equal("last", lines[1].Text);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.IndexNextAsync(cancelled.Token));
        }
        finally { File.Delete(path); }
    }
}
