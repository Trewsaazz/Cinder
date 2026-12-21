using Cinder.App.Features.LogViewer;

namespace Cinder.App.Tests.Features.LogViewer;

public class NavigationTests
{
    [Fact]
    public async Task JumpScrollAndResizeUseOnlyTheVisibleRange()
    {
        var session = new FakeLogSession(string.Join('\n', Enumerable.Range(1, 200).Select(number => $"Line {number}")));
        using var document = new LogViewerViewModel("app.log", session, "preview");
        await document.ResizeViewportAsync(10);
        await document.IndexAsync();
        Assert.Equal(10, document.VisibleLines.Count);
        Assert.Equal(1UL, document.VisibleLines[0].Number);
        Assert.Equal(190, document.ScrollMaximum);

        document.JumpLine = "100";
        await document.JumpToLineCommand.ExecuteAsync(null);
        Assert.Equal(100UL, document.VisibleLines[0].Number);
        Assert.Equal("Line 100", document.VisibleLines[0].Text);
        await document.MoveByAsync(1);
        Assert.Equal(101UL, document.VisibleLines[0].Number);
        await document.ScrollToAsync(document.ScrollMaximum);
        Assert.Equal(200UL, document.VisibleLines[^1].Number);
        await document.ResizeViewportAsync(20);
        Assert.Equal(20, document.VisibleLines.Count);
        Assert.Equal(200UL, document.VisibleLines[^1].Number);
        Assert.Equal(180, document.ScrollMaximum);
        document.JumpLine = "201";
        await document.JumpToLineCommand.ExecuteAsync(null);
        Assert.NotEmpty(document.NavigationError!);
        Assert.Equal(200UL, document.VisibleLines[^1].Number);
    }

    [Fact]
    public async Task RapidNavigationNeverAppliesAnObsoletePage()
    {
        var session = new FakeLogSession(string.Join('\n', Enumerable.Repeat("sample", 1000)));
        using var document = new LogViewerViewModel("app.log", session, "preview");
        await document.IndexAsync();
        var stale = new TaskCompletionSource<IReadOnlyList<LogLine>>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.ReadPage = (_, _, _) => stale.Task;
        var pending = document.NavigateAsync(30);
        session.ReadPage = (start, count, _) => Task.FromResult<IReadOnlyList<LogLine>>(
            Enumerable.Range(0, count).Select(i => new LogLine(start + (ulong)i + 1, "new", false)).ToArray());
        await document.NavigateAsync(80);
        stale.SetResult([new LogLine(31, "stale", false)]);
        await pending;
        Assert.Equal(81UL, document.VisibleLines[0].Number);
        Assert.Equal("new", document.VisibleLines[0].Text);
    }

    [Fact]
    public async Task SmallScrollReadsOnlyTheNewlyExposedLines()
    {
        var requests = new List<(ulong Start, int Count)>();
        var session = new FakeLogSession(string.Join('\n', Enumerable.Repeat("sample", 100)))
        {
            ReadPage = (start, count, _) =>
            {
                requests.Add((start, count));
                return Task.FromResult<IReadOnlyList<LogLine>>(Enumerable.Range(0, count)
                    .Select(i => new LogLine(start + (ulong)i + 1, "sample", false)).ToArray());
            },
        };
        using var document = new LogViewerViewModel("app.log", session, "preview");
        await document.ResizeViewportAsync(10);
        await document.IndexAsync();
        requests.Clear();
        await document.MoveByAsync(1);
        Assert.Equal((10UL, 1), Assert.Single(requests));
        Assert.Equal(2UL, document.VisibleLines[0].Number);
        Assert.Equal(11UL, document.VisibleLines[^1].Number);
    }

    [Fact]
    public async Task VirtualViewportSupportsLineNumbersBeyondInt32()
    {
        const ulong total = 5_000_000_000;
        var session = new FakeLogSession
        {
            NextIndex = _ => Task.FromResult(new IndexProgress(13, total, true)),
            ReadPage = (start, count, _) => Task.FromResult<IReadOnlyList<LogLine>>(
                Enumerable.Range(0, count).Select(i => new LogLine(start + (ulong)i + 1, "sample", false)).ToArray()),
        };
        using var document = new LogViewerViewModel("large.log", session, "preview");
        await document.IndexAsync();
        document.JumpLine = "4000000000";
        await document.JumpToLineCommand.ExecuteAsync(null);
        Assert.Equal(4_000_000_000UL, document.VisibleLines[0].Number);
        await document.NavigateAsync(ulong.MaxValue);
        Assert.Equal(total, document.VisibleLines[^1].Number);
        Assert.Equal(40, document.VisibleLines.Count);
    }
}
