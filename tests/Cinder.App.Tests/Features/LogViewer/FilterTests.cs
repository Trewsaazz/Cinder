using System.IO;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Search;
using Cinder.App.Resources;

namespace Cinder.App.Tests.Features.LogViewer;

public class FilterTests
{
    [Fact]
    public async Task FilteredViewportPreservesOriginalNumbersAndNavigatesByOrdinal()
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "ERROR ERROR\ninfo\nerror\n\nERROR\nlast", token);
            using var file = await new LogSessionFactory().OpenAsync(path, token);
            using var document = new LogViewerViewModel(path, file, "preview");
            await document.ResizeViewportAsync(2);
            await document.IndexAsync();
            document.Filter.Query = "error";
            await document.Filter.ApplyCommand.ExecuteAsync(null);
            Assert.Equal(3UL, document.Filter.Count);
            Assert.Equal([1UL, 3UL], document.VisibleLines.Select(line => line.Number));
            await document.MoveByAsync(1);
            Assert.Equal([3UL, 5UL], document.VisibleLines.Select(line => line.Number));
            await document.NavigateOriginalAsync(1, token);
            Assert.Equal(1UL, document.VisibleLines[0].Number);
            await document.NavigateOriginalAsync(2, token);
            Assert.Equal(Strings.Filter_LineUnavailable, document.NavigationError);
            document.Filter.Exclude = true;
            document.Filter.MatchCase = true;
            await document.Filter.ApplyCommand.ExecuteAsync(null);
            Assert.Equal(5UL, document.Filter.Count);
            Assert.Equal([1UL, 2UL], document.VisibleLines.Select(line => line.Number));
            document.Filter.UseRegex = true;
            document.Filter.Query = "[";
            await document.Filter.ApplyCommand.ExecuteAsync(null);
            Assert.NotNull(document.Filter.Error);
            Assert.False(document.Filter.IsActive);
            await document.Filter.ClearCommand.ExecuteAsync(null);
            Assert.Equal([1UL, 2UL], document.VisibleLines.Select(line => line.Number));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task FilterResultsBecomeAvailableAsTheIndexAdvances()
    {
        var cursor = new FakeSearchSession([new(0, 1, 0, 0, ""), new(1, 3, 0, 0, "")]);
        var pendingIndex = new TaskCompletionSource<IndexProgress>(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = 0;
        using var session = new FakeLogSession("error\nother\nerror")
        {
            OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor),
            NextIndex = _ => ++steps == 1 ? Task.FromResult(new IndexProgress(6, 1, false)) : pendingIndex.Task
        };
        using var document = new LogViewerViewModel("app.log", session, "preview");
        var indexing = document.IndexAsync();
        document.Filter.Query = "error";
        await document.Filter.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(1UL, document.Filter.Count);
        Assert.Equal(1UL, Assert.Single(document.VisibleLines).Number);
        pendingIndex.SetResult(new IndexProgress(session.Length, 3, true));
        await indexing;
        Assert.Equal(2UL, document.Filter.Count);
        Assert.Equal([1UL, 3UL], document.VisibleLines.Select(line => line.Number));
    }

    [Fact]
    public async Task CancelKeepsCompletedFilteredLines()
    {
        var cursor = new FakeSearchSession([new(0, 1, 0, 0, ""), new(1, 3, 0, 0, "")]);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = 0;
        cursor.Advance = async token =>
        {
            if (++steps == 1) return new(5, 1, false);
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        };
        using var session = new FakeLogSession("error\nother\nerror") { OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor) };
        using var document = new LogViewerViewModel("app.log", session, "preview");
        await document.IndexAsync();
        document.Filter.Query = "error";
        var filtering = document.Filter.ApplyCommand.ExecuteAsync(null);
        await entered.Task;
        Assert.Equal(1UL, document.Filter.Count);
        document.Filter.CancelCommand.Execute(null);
        await filtering;
        Assert.True(document.Filter.IsActive);
        Assert.Equal(1UL, Assert.Single(document.VisibleLines).Number);
        await document.Filter.ClearCommand.ExecuteAsync(null);
        Assert.True(cursor.IsDisposed);
        Assert.Equal(3, document.VisibleLines.Count);
    }
}
