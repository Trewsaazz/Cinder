using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Timeline;
using Cinder.App.Resources;

namespace Cinder.App.Tests.Features.LogViewer;

public class TimelineTests
{
    [Fact]
    public async Task NativeTimelineCountsAndNavigatesUnorderedEncodedLines()
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "2026-03-01T10:00:00+02:00 start\r\nunknown\n2026-03-01 07:30:00Z end\n2026-03-01 08:00:05 later", Encoding.Unicode, token);
            using var file = await new LogSessionFactory().OpenAsync(path, token);
            using var document = new LogViewerViewModel(path, file, "preview");
            await document.ResizeViewportAsync(1);
            await document.IndexAsync();
            await document.Timeline.ScanCommand.ExecuteAsync(null);
            Assert.Equal(3UL, (ulong)document.Timeline.Buckets.Sum(row => (long)row.Count));
            Assert.Equal(31, document.Timeline.Buckets.Count);
            Assert.Equal(2UL, document.Timeline.Buckets[^1].Count);
            await document.Timeline.SelectBucketCommand.ExecuteAsync(document.Timeline.Buckets[0]);
            Assert.Equal(3UL, Assert.Single(document.VisibleLines).Number);
            document.Timeline.TargetTime = "2026-03-01 08:00:04Z";
            await document.Timeline.JumpCommand.ExecuteAsync(null);
            Assert.Equal(4UL, Assert.Single(document.VisibleLines).Number);
            document.Timeline.TargetTime = "invalid";
            await document.Timeline.JumpCommand.ExecuteAsync(null);
            Assert.Equal(Strings.Timeline_InvalidTime, document.Timeline.Error);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AdaptiveBucketsRetainCountsAcrossTheEpochAndDistantDates()
    {
        var histogram = new TimelineHistogram();
        histogram.Add(new(1, -60_000_001));
        histogram.Add(new(2, 0));
        histogram.Add(new(3, 60_000_000L * 10_000));
        histogram.Add(new(4, -60_000_001));
        var rows = histogram.Rows();
        Assert.InRange(rows.Count, 1, 120);
        Assert.Equal(4L, rows.Sum(row => (long)row.Count));
        Assert.Equal(2UL, rows[0].Count);
        Assert.Equal(1UL, rows[0].FirstLine);
        Assert.Equal(3UL, rows[^1].FirstLine);
    }

    [Fact]
    public async Task CancellationKeepsCompletedBuckets()
    {
        var cursor = new FakeTimestampSession([new TimestampPage(1, false, [new(1, 0)])]);
        var file = new FakeLogSession { OpenTimestamp = _ => Task.FromResult<ITimestampSession>(cursor) };
        using var model = new TimelineViewModel(file, (_, _) => Task.CompletedTask);
        var scanning = model.ScanCommand.ExecuteAsync(null);
        await cursor.Waiting.Task;
        model.CancelCommand.Execute(null);
        await scanning;
        Assert.Equal(1UL, Assert.Single(model.Buckets).Count);
        Assert.Equal(Strings.Timeline_Cancelled, model.Status);
        Assert.True(cursor.IsDisposed);
    }
}

internal sealed class FakeTimestampSession(IReadOnlyList<TimestampPage> pages) : ITimestampSession
{
    private int _next;
    public TaskCompletionSource Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool IsDisposed { get; private set; }
    public async Task<TimestampPage> StepAsync(CancellationToken token)
    {
        if (_next < pages.Count) return pages[_next++];
        Waiting.TrySetResult();
        await Task.Delay(Timeout.Infinite, token);
        throw new InvalidOperationException();
    }
    public void Dispose() => IsDisposed = true;
}
