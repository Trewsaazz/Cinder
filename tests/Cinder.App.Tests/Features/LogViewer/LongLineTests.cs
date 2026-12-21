using System.IO;
using Cinder.App.Features.LogViewer;

namespace Cinder.App.Tests.Features.LogViewer;

public class LongLineTests
{
    [Fact]
    public async Task NativeSessionReadsTheMiddleAndEndOfAMultiMegabyteLine()
    {
        var path = Path.GetTempFileName();
        try
        {
            var prefix = new string('x', 2 * 1024 * 1024);
            var text = prefix + "😀éZ\nlast";
            await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
            using var session = await new LogSessionFactory().OpenAsync(path, TestContext.Current.CancellationToken);
            IndexProgress progress;
            do { progress = await session.IndexNextAsync(TestContext.Current.CancellationToken); } while (!progress.IsComplete);
            Assert.Equal(2UL, progress.LineCount);
            var first = Assert.Single(await session.ReadLinesAsync(0, 1, TestContext.Current.CancellationToken));
            Assert.True(first.IsTruncated);
            Assert.Equal((ulong)prefix.Length + 7, first.ByteLength);
            var middle = Assert.Single(await session.ReadLinesAsync(0, 1, TestContext.Current.CancellationToken, (ulong)prefix.Length / 2));
            Assert.Equal(LogSession.LineSliceBytes, middle.Text.Length);
            var last = Assert.Single(await session.ReadLinesAsync(0, 1, TestContext.Current.CancellationToken, (ulong)prefix.Length + 1));
            Assert.Equal((ulong)prefix.Length, last.SliceOffset);
            Assert.Equal("😀éZ", last.Text);
            Assert.False(last.IsTruncated);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task SwitchingHorizontalPortionReloadsVisibleLinesAndReachesTheLastByte()
    {
        var session = new FakeLogSession(new string('x', 20000) + "END\nshort");
        using var document = new LogViewerViewModel("long.log", session, "preview");
        await document.IndexAsync();
        Assert.True(document.HasLongLines);
        Assert.Equal(20002, document.SliceScrollMaximum);
        await document.ScrollLongLineAsync(20000);
        Assert.Equal("END", document.VisibleLines[0].Text);
        Assert.Equal(20000UL, document.VisibleLines[0].SliceOffset);
        Assert.Empty(document.VisibleLines[1].Text);
        await document.ScrollLongLineAsync(document.SliceScrollMaximum);
        Assert.Equal("D", document.VisibleLines[0].Text);
        await document.ScrollLongLineAsync(0);
        Assert.Equal(LogSession.LineSliceBytes, document.VisibleLines[0].Text.Length);
    }
}
