using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Resources;
using System.Diagnostics;

namespace Cinder.App.Features.Search;

internal sealed partial class SearchViewModel(ILogSession file, Func<SearchMatch, CancellationToken, Task> navigate, Action? beginInspect = null) : ObservableObject, IDisposable
{
    private ISearchSession? _search;
    private CancellationTokenSource? _scanning, _pageLoading, _selecting;
    private bool _disposed;
    private const double MaxExactScrollRange = 1L << 53;

    public event EventHandler? MatchesChanged;
    public event EventHandler? FocusRequested;

    [ObservableProperty] public partial bool IsVisible { get; private set; }
    [ObservableProperty] public partial string Query { get; set; } = string.Empty;
    [ObservableProperty] public partial bool MatchCase { get; set; }
    [ObservableProperty] public partial bool WholeWord { get; set; }
    [ObservableProperty] public partial bool UseRegex { get; set; }
    [ObservableProperty] public partial bool IsSearching { get; private set; }
    [ObservableProperty] public partial string? ErrorMessage { get; private set; }
    [ObservableProperty] public partial string? Status { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressPercent))]
    public partial ulong BytesScanned { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollMaximum))]
    [NotifyPropertyChangedFor(nameof(ScrollPosition))]
    [NotifyPropertyChangedFor(nameof(SelectionDescription))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand))]
    public partial ulong ResultCount { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionDescription))]
    public partial SearchMatch? SelectedMatch { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<SearchMatch> Results { get; private set; } = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollPosition))]
    public partial ulong ResultStart { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollMaximum))]
    [NotifyPropertyChangedFor(nameof(ScrollPosition))]
    public partial int PageSize { get; private set; } = 12;

    public double ProgressPercent => file.Length == 0 ? 100 : 100d * BytesScanned / file.Length;
    private ulong MaxStart => ResultCount > (ulong)PageSize ? ResultCount - (ulong)PageSize : 0;
    public double ScrollMaximum => Math.Min(MaxStart, MaxExactScrollRange);
    public double ScrollPosition => MaxStart <= MaxExactScrollRange ? ResultStart : (double)ResultStart / MaxStart * ScrollMaximum;
    public string? SelectionDescription => SelectedMatch is { } selected ? string.Format(Strings.Search_Selected, selected.Index + 1, ResultCount) : null;

    partial void OnQueryChanged(string value) => Reset();
    partial void OnMatchCaseChanged(bool value) => Reset();
    partial void OnWholeWordChanged(bool value) => Reset();
    partial void OnUseRegexChanged(bool value) => Reset();

    [RelayCommand]
    public void Show()
    {
        beginInspect?.Invoke();
        IsVisible = true;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Close() { Reset(); IsVisible = false; }

    [RelayCommand]
    private void Cancel() { _scanning?.Cancel(); _selecting?.Cancel(); }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task FindAsync()
    {
        if (_disposed) return;
        beginInspect?.Invoke();
        Reset();
        if (Query.Length == 0) { ErrorMessage = Strings.Search_EnterQuery; return; }
        using var operation = new CancellationTokenSource();
        _scanning = operation;
        IsSearching = true;
        Status = string.Format(Strings.Search_Searching, 0);
        var options = (MatchCase ? SearchOptions.MatchCase : SearchOptions.None) |
            (WholeWord ? SearchOptions.WholeWord : SearchOptions.None) | (UseRegex ? SearchOptions.Regex : SearchOptions.None);
        ISearchSession? candidate = null;
        Task firstSelection = Task.CompletedTask;
        bool selectedFirst = false;
        try
        {
            candidate = await file.CreateSearchAsync(Query, options, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_scanning, operation)) return;
            var search = candidate;
            _search = search;
            candidate = null;
            var timer = Stopwatch.StartNew();
            SearchProgress progress;
            do
            {
                progress = await search.StepAsync(operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (progress.IsComplete || (ResultCount == 0 && progress.MatchCount > 0) || timer.ElapsedMilliseconds >= 50)
                {
                    await PublishProgressAsync(search, progress);
                    operation.Token.ThrowIfCancellationRequested();
                    if (!selectedFirst && ResultCount > 0)
                    {
                        selectedFirst = true;
                        if (SelectedMatch is null && _selecting is null) firstSelection = SelectIndexAsync(0);
                    }
                    timer.Restart();
                }
            } while (!progress.IsComplete);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            if (ReferenceEquals(_scanning, operation))
            {
                await PublishPartialAsync();
                if (ReferenceEquals(_scanning, operation)) Status = string.Format(Strings.Search_Cancelled, ResultCount);
            }
        }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException error)
        {
            if (ReferenceEquals(_scanning, operation))
            {
                await PublishPartialAsync();
                if (ReferenceEquals(_scanning, operation))
                {
                    ErrorMessage = error.Message;
                    Status = string.Format(Strings.Search_Complete, ResultCount);
                }
            }
        }
        finally
        {
            candidate?.Dispose();
            if (ReferenceEquals(_scanning, operation)) { _scanning = null; IsSearching = false; }
        }
        await firstSelection;
    }

    private async Task PublishPartialAsync()
    {
        if (_search is not { } search) return;
        try { await PublishProgressAsync(search, await search.GetProgressAsync(CancellationToken.None)); }
        catch (ObjectDisposedException) when (!ReferenceEquals(_search, search)) { }
        catch (CoreException error) { if (ReferenceEquals(_search, search)) ErrorMessage = error.Message; }
    }

    private async Task PublishProgressAsync(ISearchSession search, SearchProgress progress)
    {
        if (!ReferenceEquals(_search, search)) return;
        BytesScanned = progress.BytesScanned;
        var changed = ResultCount != progress.MatchCount;
        ResultCount = progress.MatchCount;
        Status = progress.IsComplete && ResultCount == 0 ? Strings.Search_NoMatches :
            string.Format(progress.IsComplete ? Strings.Search_Complete : Strings.Search_Searching, ResultCount);
        if (changed)
        {
            MatchesChanged?.Invoke(this, EventArgs.Empty);
            if (Results.Count < (int)Math.Min((ulong)PageSize, ResultCount - ResultStart))
                await LoadPageAsync(ResultStart);
        }
    }

    public Task ResizeResultsAsync(int count)
    {
        count = Math.Clamp(count, 1, 128);
        if (count == PageSize) return Task.CompletedTask;
        PageSize = count;
        return LoadPageAsync(ResultStart);
    }

    public Task ScrollResultsAsync(double position)
    {
        var value = Math.Clamp(position, 0, ScrollMaximum);
        var offset = MaxStart <= MaxExactScrollRange ? (ulong)Math.Round(value)
            : value == ScrollMaximum ? MaxStart : (ulong)(value / ScrollMaximum * MaxStart);
        return LoadPageAsync(offset);
    }

    private async Task LoadPageAsync(ulong start)
    {
        if (_search is not { } search) return;
        ResultStart = Math.Min(start, MaxStart);
        _pageLoading?.Cancel();
        using var operation = new CancellationTokenSource();
        _pageLoading = operation;
        try
        {
            var count = (int)Math.Min((ulong)PageSize, ResultCount - ResultStart);
            var rows = await search.ReadResultsAsync(ResultStart, count, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (ReferenceEquals(_search, search)) Results = rows;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException error) { if (!operation.IsCancellationRequested && ReferenceEquals(_search, search)) ErrorMessage = error.Message; }
        finally { if (ReferenceEquals(_pageLoading, operation)) _pageLoading = null; }
    }

    private bool HasResults() => ResultCount > 0;

    [RelayCommand(CanExecute = nameof(HasResults), AllowConcurrentExecutions = true)]
    private Task NextAsync() => ResultCount == 0 ? Task.CompletedTask :
        SelectIndexAsync(SelectedMatch is { } current ? (current.Index + 1) % ResultCount : 0);
    [RelayCommand(CanExecute = nameof(HasResults), AllowConcurrentExecutions = true)]
    private Task PreviousAsync() => ResultCount == 0 ? Task.CompletedTask :
        SelectIndexAsync(SelectedMatch is { Index: > 0 } current ? current.Index - 1 : ResultCount - 1);
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SelectResultAsync(SearchMatch? match) => match is null ? Task.CompletedTask : SelectIndexAsync(match.Index);

    public async Task SelectIndexAsync(ulong index)
    {
        if (_search is not { } search || index >= ResultCount) return;
        _selecting?.Cancel();
        using var operation = new CancellationTokenSource();
        _selecting = operation;
        try
        {
            var match = Results.FirstOrDefault(row => row.Index == index);
            match ??= (await search.ReadResultsAsync(index, 1, operation.Token)).Single();
            operation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_search, search)) return;
            SelectedMatch = match;
            MatchesChanged?.Invoke(this, EventArgs.Empty);
            if (index < ResultStart || index - ResultStart >= (ulong)PageSize) await LoadPageAsync(index);
            operation.Token.ThrowIfCancellationRequested();
            await navigate(match, operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException error) { if (!operation.IsCancellationRequested && ReferenceEquals(_search, search)) ErrorMessage = error.Message; }
        finally { if (ReferenceEquals(_selecting, operation)) _selecting = null; }
    }

    public async Task<IReadOnlyList<HighlightedLine>> HighlightAsync(IReadOnlyList<LogLine> lines, CancellationToken token)
    {
        var search = _search;
        if (search is null || ResultCount == 0) return lines.Select(line => new HighlightedLine(line, [])).ToArray();
        var selected = SelectedMatch?.Index;
        var result = new List<HighlightedLine>(lines.Count);
        foreach (var line in lines)
        {
            token.ThrowIfCancellationRequested();
            var length = HighlightedLine.Source(line).Length;
            var ranges = await search.ReadLineMatchesAsync(line.Number, line.SliceOffset, length, token);
            result.Add(HighlightedLine.Create(line, ranges, selected));
        }
        token.ThrowIfCancellationRequested();
        return result;
    }

    public void ReportError(string message) => ErrorMessage = message;

    private void Reset()
    {
        _scanning?.Cancel(); _scanning = null;
        _selecting?.Cancel(); _selecting = null;
        _pageLoading?.Cancel(); _pageLoading = null;
        var old = _search;
        _search = null;
        old?.Dispose();
        IsSearching = false;
        SelectedMatch = null;
        Results = [];
        ResultStart = 0;
        ResultCount = 0;
        BytesScanned = 0;
        Status = null;
        ErrorMessage = null;
        MatchesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Invalidate() => Reset();
    public void Dispose() { _disposed = true; Reset(); }
}
