using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Tests.Features.LogViewer;

public class IndexingTests
{
    [Fact]
    public async Task FirstIndexedLineIsAvailableBeforeCompletionAndCancelStopsWork()
    {
        var session = new FakeLogSession();
        var calls = 0;
        session.NextIndex = token => ++calls == 1
            ? Task.FromResult(new IndexProgress(6, 1, false))
            : WaitForCancellation(token);
        using var document = new LogViewerViewModel("app.log", session, "initial preview");
        var indexing = document.IndexAsync();
        Assert.True(document.IsIndexing);
        Assert.Equal(6UL, document.Progress.BytesScanned);
        Assert.Equal("first", Assert.Single(document.VisibleLines).Text);
        document.CancelIndexCommand.Execute(null);
        await indexing;
        Assert.Equal(Strings.Log_IndexCancelled, document.IndexStatus);
        Assert.False(document.IsIndexing);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task IndexingErrorsAreVisibleAndSuccessfulIndexReachesOneHundredPercent()
    {
        using var completed = new LogViewerViewModel("one.log", new FakeLogSession(), "preview");
        await completed.IndexAsync();
        Assert.Equal(100, completed.ProgressPercent);
        Assert.Equal(2UL, completed.Progress.LineCount);
        Assert.False(completed.IsIndexing);
        var session = new FakeLogSession { NextIndex = _ => Task.FromException<IndexProgress>(new CoreException("Changed")) };
        using var failed = new LogViewerViewModel("two.log", session, "preview");
        await failed.IndexAsync();
        Assert.Equal("Changed", failed.IndexError);
        Assert.False(failed.IsIndexing);
    }

    private static async Task<IndexProgress> WaitForCancellation(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException();
    }
}
