using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Search;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Tests.Features.LogViewer;

public class SearchTests
{
    [Fact]
    public async Task NativeSearchUsesOriginalEncodedOffsetsAndPagesMatches()
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "café 😀 ERROR error\r\nterror\nERROR42\nlast error", Encoding.Unicode, token);
            using var file = await new LogSessionFactory().OpenAsync(path, token);
            using var search = await file.CreateSearchAsync("error", SearchOptions.WholeWord, token);
            SearchProgress progress;
            do { progress = await search.StepAsync(token); } while (!progress.IsComplete);
            Assert.Equal(3UL, progress.MatchCount);
            var matches = await search.ReadResultsAsync(0, 3, token);
            Assert.Equal([1UL, 1UL, 4UL], matches.Select(match => match.LineNumber));
            Assert.Equal([16UL, 28UL], matches.Take(2).Select(match => match.ByteOffset));
            Assert.Equal("ERROR", matches[0].Excerpt);
            Assert.Equal("error", matches[1].Excerpt);
            var ranges = await search.ReadLineMatchesAsync(1, 18, 12, token);
            Assert.Equal(2, ranges.Count);
            Assert.Equal(10UL, ranges[0].Length);
            using var regex = await file.CreateSearchAsync(@"error\d+", SearchOptions.Regex, token);
            Assert.Equal(1UL, (await regex.StepAsync(token)).MatchCount);
            await Assert.ThrowsAsync<CoreException>(() => file.CreateSearchAsync("[", SearchOptions.Regex, token));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task NativeSearchCancellationRetainsPartialResults()
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "match\n" + new string('a', 2 * 1024 * 1024) + "\nmatch", token);
            using var file = await new LogSessionFactory().OpenAsync(path, token);
            using var search = await file.CreateSearchAsync("match", SearchOptions.None, token);
            var progress = await search.StepAsync(token);
            Assert.False(progress.IsComplete);
            Assert.Equal(1UL, progress.MatchCount);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search.StepAsync(cancelled.Token));
            Assert.Equal(1UL, (await search.GetProgressAsync(token)).MatchCount);
            Assert.Equal("match", Assert.Single(await search.ReadResultsAsync(0, 10, token)).Excerpt);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task FindNextPreviousClickAndQueryChangeUseOrderedOccurrences()
    {
        var matches = new SearchMatch[] { new(0, 1, 0, 5, "error"), new(1, 1, 6, 5, "ERROR"), new(2, 3, 0, 5, "error") };
        var cursor = new FakeSearchSession(matches);
        using var session = new FakeLogSession("error ERROR\nother\nerror") { OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor) };
        var navigated = new List<ulong>();
        using var model = new SearchViewModel(session, (match, _) => { navigated.Add(match.Index); return Task.CompletedTask; });
        model.Query = "error";
        await model.FindCommand.ExecuteAsync(null);
        Assert.Equal(3UL, model.ResultCount);
        Assert.Equal(0UL, model.SelectedMatch!.Index);
        await model.NextCommand.ExecuteAsync(null);
        Assert.Equal(1UL, model.SelectedMatch!.Index);
        await model.PreviousCommand.ExecuteAsync(null);
        await model.PreviousCommand.ExecuteAsync(null);
        Assert.Equal(2UL, model.SelectedMatch!.Index);
        await model.SelectResultCommand.ExecuteAsync(matches[1]);
        Assert.Equal([0UL, 1UL, 0UL, 2UL, 1UL], navigated);
        model.Query = "new";
        Assert.True(cursor.IsDisposed);
        Assert.Empty(model.Results);
        Assert.Null(model.SelectedMatch);
    }

    [Fact]
    public async Task IncrementalSearchPublishesResultsAndCancelKeepsThem()
    {
        var matches = new SearchMatch[] { new(0, 1, 0, 5, "match"), new(1, 2, 0, 5, "match") };
        var cursor = new FakeSearchSession(matches);
        var steps = 0;
        cursor.Advance = async token =>
        {
            if (++steps == 1) return new SearchProgress(6, 1, false);
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        };
        using var session = new FakeLogSession("match\nmatch") { OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor) };
        using var model = new SearchViewModel(session, (_, _) => Task.CompletedTask);
        model.Query = "match";
        var running = model.FindCommand.ExecuteAsync(null);
        Assert.True(model.IsSearching);
        Assert.Equal(1UL, model.ResultCount);
        Assert.Single(model.Results);
        model.CancelCommand.Execute(null);
        await running;
        Assert.False(model.IsSearching);
        Assert.Contains("Cancelled", model.Status);
        Assert.Single(model.Results);
        Assert.False(cursor.IsDisposed);
    }

    [Fact]
    public async Task ObsoleteResultPageIsNotApplied()
    {
        var matches = Enumerable.Range(0, 50).Select(i => new SearchMatch((ulong)i, (ulong)i + 1, 0, 5, "match")).ToArray();
        var cursor = new FakeSearchSession(matches);
        using var session = new FakeLogSession { OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor) };
        using var model = new SearchViewModel(session, (_, _) => Task.CompletedTask);
        model.Query = "match";
        await model.ResizeResultsAsync(2);
        await model.FindCommand.ExecuteAsync(null);
        var stale = new TaskCompletionSource<IReadOnlyList<SearchMatch>>(TaskCreationOptions.RunContinuationsAsynchronously);
        cursor.ReadPage = (start, count, _) => start == 10 ? stale.Task : Task.FromResult<IReadOnlyList<SearchMatch>>(matches.Skip((int)start).Take(count).ToArray());
        var pending = model.ScrollResultsAsync(10);
        await model.ScrollResultsAsync(20);
        stale.SetResult(matches.Skip(10).Take(2).ToArray());
        await pending;
        Assert.Equal(20UL, model.ResultStart);
        Assert.Equal(20UL, model.Results[0].Index);
    }

    [Fact]
    public async Task SearchNavigationResumesAnIncompleteIndexAndOpensTheMatchPortion()
    {
        var matches = new SearchMatch[] { new(0, 2, 15_000, 5, "error") };
        var cursor = new FakeSearchSession(matches);
        var pendingIndex = new TaskCompletionSource<IndexProgress>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var session = new FakeLogSession("first\n" + new string('x', 15000) + "error")
        {
            OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(cursor),
            NextIndex = _ => pendingIndex.Task,
        };
        using var document = new LogViewerViewModel("app.log", session, "preview");
        document.Search.Query = "error";
        var searching = document.Search.FindCommand.ExecuteAsync(null);
        Assert.True(document.IsIndexing);
        Assert.Equal(1UL, document.Search.ResultCount);
        pendingIndex.SetResult(new IndexProgress(session.Length, 2, true));
        await searching;
        Assert.Equal(2UL, document.Search.SelectedMatch!.LineNumber);
        Assert.Equal(15000UL, document.SliceOffset);
        Assert.Equal("error", document.VisibleLines[1].Text);
    }

    [Fact]
    public async Task NewQuerySupersedesAnActiveSearch()
    {
        var stale = new FakeSearchSession([new(0, 1, 0, 3, "old")]);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stale.Advance = async token => { entered.SetResult(); await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException(); };
        var current = new FakeSearchSession([new(0, 2, 0, 3, "new")]);
        using var session = new FakeLogSession { OpenSearch = (query, _, _) => Task.FromResult<ISearchSession>(query == "old" ? stale : current) };
        using var model = new SearchViewModel(session, (_, _) => Task.CompletedTask);
        model.Query = "old";
        var previous = model.FindCommand.ExecuteAsync(null);
        await entered.Task;
        model.Query = "new";
        await model.FindCommand.ExecuteAsync(null);
        await previous;
        Assert.True(stale.IsDisposed);
        Assert.Equal("new", Assert.Single(model.Results).Excerpt);
        Assert.Equal(2UL, model.SelectedMatch!.LineNumber);
        Assert.Equal(string.Format(Strings.Search_Complete, 1), model.Status);
    }

    [Fact]
    public void HighlightsMapUnicodeAndCrossingByteRangesToDisplayedText()
    {
        var line = new LogLine(1, "é😀x", false, 17, 10, Encoding.UTF8.GetBytes("é😀x"));
        var spans = HighlightedLine.Create(line, [new(0, 9, 3), new(1, 12, 4), new(2, 17, 0)], 1).Highlights;
        var prefix = Strings.Log_PreviousText.Length;
        Assert.Equal([new(prefix, 1, false), new(prefix + 1, 2, true), new(prefix + 4, 0, false)], spans);
    }
}

internal sealed class FakeSearchSession(IReadOnlyList<SearchMatch> matches) : ISearchSession
{
    private SearchProgress _progress;
    public bool IsDisposed { get; private set; }
    public Func<CancellationToken, Task<SearchProgress>>? Advance { get; set; }
    public Func<ulong, int, CancellationToken, Task<IReadOnlyList<SearchMatch>>>? ReadPage { get; set; }
    public async Task<SearchProgress> StepAsync(CancellationToken token)
    {
        _progress = Advance is null ? new(100, (ulong)matches.Count, true) : await Advance(token);
        return _progress;
    }
    public Task<SearchProgress> GetProgressAsync(CancellationToken token) => Task.FromResult(_progress);
    public Task<IReadOnlyList<SearchMatch>> ReadResultsAsync(ulong start, int count, CancellationToken token) =>
        ReadPage?.Invoke(start, count, token) ?? Task.FromResult<IReadOnlyList<SearchMatch>>(matches.Take((int)_progress.MatchCount).Skip((int)start).Take(count).ToArray());
    public Task<IReadOnlyList<MatchRange>> ReadLineMatchesAsync(ulong line, ulong start, int length, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<MatchRange>>(matches.Take((int)_progress.MatchCount).Where(match => match.LineNumber == line &&
            match.ByteOffset + match.ByteLength >= start && match.ByteOffset <= start + (ulong)length)
            .Select(match => new MatchRange(match.Index, match.ByteOffset, match.ByteLength)).ToArray());
    public Task<ulong> LowerBoundAsync(ulong zeroBasedLine, CancellationToken token) =>
        Task.FromResult((ulong)matches.Take((int)_progress.MatchCount).Count(match => match.LineNumber - 1 < zeroBasedLine));
    public void Dispose() => IsDisposed = true;
}
