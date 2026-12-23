using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Search;
using Cinder.App.Interop;
using Cinder.App.Resources;
using System.Diagnostics;

namespace Cinder.App.Features.Filters;

internal sealed partial class FilterViewModel(ILogSession file, Func<ulong> indexedCount,
    Func<bool, Task> refresh, Action resumeIndex, Action? beginInspect = null) : ObservableObject, IDisposable
{
    private ISearchSession? _cursor;
    private CancellationTokenSource? _scan;
    private bool _disposed;
    [ObservableProperty] public partial bool IsVisible { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonLabel))]
    public partial bool IsActive { get; private set; }
    [ObservableProperty] public partial bool IsScanning { get; private set; }
    [ObservableProperty] public partial string Query { get; set; } = string.Empty;
    [ObservableProperty] public partial bool Exclude { get; set; }
    [ObservableProperty] public partial bool UseRegex { get; set; }
    [ObservableProperty] public partial bool MatchCase { get; set; }
    [ObservableProperty] public partial string? Error { get; private set; }
    [ObservableProperty] public partial string? Status { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvailableDescription))]
    public partial ulong Count { get; private set; }
    [ObservableProperty] public partial double Percent { get; private set; }

    public string ButtonLabel => IsActive ? Strings.Filter_Active : Strings.Filter_Title;
    public string AvailableDescription => string.Format(Strings.Filter_Available, Count);
    internal SavedFilter CurrentDefinition => new(Query, Exclude, UseRegex, MatchCase);
    internal SavedFilter? ActiveDefinition { get; private set; }

    internal async Task RestoreAsync(SavedFilter filter, CancellationToken token)
    {
        Query = filter.Query;
        Exclude = filter.Exclude;
        UseRegex = filter.UseRegex;
        MatchCase = filter.MatchCase;
        IsVisible = true;
        using var registration = token.Register(() => _scan?.Cancel());
        token.ThrowIfCancellationRequested();
        await ApplyAsync();
        token.ThrowIfCancellationRequested();
    }

    [RelayCommand] private void Show() { beginInspect?.Invoke(); IsVisible = !IsVisible; }
    [RelayCommand] private void Cancel() => _scan?.Cancel();
    [RelayCommand] private async Task ClearAsync()
    {
        Reset();
        await refresh(true);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ApplyAsync()
    {
        if (_disposed) return;
        beginInspect?.Invoke();
        Reset();
        var query = Query;
        using var operation = new CancellationTokenSource();
        _scan = operation;
        IsScanning = true;
        var options = (Exclude ? SearchOptions.ExcludeLines : SearchOptions.IncludeLines) |
            (UseRegex ? SearchOptions.Regex : SearchOptions.None) | (MatchCase ? SearchOptions.MatchCase : SearchOptions.None);
        ISearchSession? candidate = null;
        try
        {
            await refresh(true);
            operation.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(query)) { Error = Strings.Search_EnterQuery; return; }
            candidate = await file.CreateSearchAsync(query, options, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            var cursor = candidate;
            _cursor = cursor;
            ActiveDefinition = new(query, options.HasFlag(SearchOptions.ExcludeLines), options.HasFlag(SearchOptions.Regex), options.HasFlag(SearchOptions.MatchCase));
            candidate = null;
            IsActive = true;
            resumeIndex();
            await refresh(true);
            operation.Token.ThrowIfCancellationRequested();
            var timer = Stopwatch.StartNew();
            SearchProgress progress;
            do
            {
                progress = await cursor.StepAsync(operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (progress.IsComplete || (Count == 0 && progress.MatchCount > 0) || timer.ElapsedMilliseconds >= 50)
                {
                    Percent = progress.IsComplete || file.Length == 0 ? 100 : 100d * progress.BytesScanned / file.Length;
                    Status = string.Format(progress.IsComplete ? Strings.Filter_Complete : Strings.Filter_Scanning, progress.MatchCount);
                    await RefreshAvailableAsync();
                    timer.Restart();
                }
                operation.Token.ThrowIfCancellationRequested();
            } while (!progress.IsComplete);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            if (ReferenceEquals(_scan, operation))
            {
                await RefreshAvailableAsync();
                if (ReferenceEquals(_scan, operation)) Status = Strings.Filter_Cancelled;
            }
        }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException error)
        {
            if (ReferenceEquals(_scan, operation))
            {
                await RefreshAvailableAsync();
                if (ReferenceEquals(_scan, operation)) { Error = error.Message; Status = Strings.Filter_Stopped; }
            }
        }
        finally
        {
            candidate?.Dispose();
            if (ReferenceEquals(_scan, operation)) { _scan = null; IsScanning = false; }
        }
    }

    public async Task RefreshAvailableAsync()
    {
        if (_cursor is not { } cursor) return;
        try
        {
            var count = await cursor.LowerBoundAsync(indexedCount(), CancellationToken.None);
            if (!ReferenceEquals(_cursor, cursor) || count <= Count) return;
            Count = count;
            await refresh(false);
        }
        catch (ObjectDisposedException) when (!ReferenceEquals(_cursor, cursor)) { }
        catch (CoreException error) { if (ReferenceEquals(_cursor, cursor)) Error = error.Message; }
    }

    public async Task<ulong?> LocateAsync(ulong original, CancellationToken token)
    {
        if (_cursor is not { } cursor) return null;
        try
        {
            var ordinal = await cursor.LowerBoundAsync(original - 1, token);
            if (!ReferenceEquals(cursor, _cursor) || ordinal >= Count) return null;
            var page = await cursor.ReadResultsAsync(ordinal, 1, token);
            return ReferenceEquals(cursor, _cursor) && page.Count == 1 && page[0].LineNumber == original ? ordinal : null;
        }
        catch (ObjectDisposedException) when (!ReferenceEquals(cursor, _cursor)) { return null; }
    }

    public async Task<IReadOnlyList<LogLine>> ReadPageAsync(ulong start, int count, ulong offset, CancellationToken token)
    {
        if (_cursor is not { } cursor) return [];
        var matches = await cursor.ReadResultsAsync(start, count, token);
        token.ThrowIfCancellationRequested();
        var lines = new List<LogLine>(matches.Count);
        for (var index = 0; index < matches.Count;)
        {
            var length = 1;
            while (index + length < matches.Count && matches[index + length].LineNumber == matches[index].LineNumber + (ulong)length)
                length++;
            lines.AddRange(await file.ReadLinesAsync(matches[index].LineNumber - 1, length, token, offset));
            index += length;
        }
        return lines;
    }

    private void Reset()
    {
        _scan?.Cancel(); _scan = null;
        var old = _cursor; _cursor = null; old?.Dispose();
        IsActive = false; IsScanning = false; Count = 0; Percent = 0; Status = null; Error = null;
        ActiveDefinition = null;
    }

    public void Invalidate() => Reset();
    public void Dispose() { _disposed = true; Reset(); }
}
