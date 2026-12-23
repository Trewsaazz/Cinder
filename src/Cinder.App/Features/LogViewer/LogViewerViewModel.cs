using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Interop;
using Cinder.App.Resources;
using Cinder.App.Features.Search;
using Cinder.App.Features.Filters;
using Cinder.App.Features.Annotations;
using Cinder.App.Features.Timeline;
using System.Diagnostics;

namespace Cinder.App.Features.LogViewer;

internal sealed partial class LogViewerViewModel : ObservableObject, IDisposable
{
    private readonly ILogSession _session;
    private CancellationTokenSource? _indexing;
    private CancellationTokenSource? _pageLoad;
    private CancellationTokenSource? _highlighting;
    private ulong _loadedSliceOffset;
    private bool _disposed;
    private readonly Func<LogFormatOptions, Task>? _applyFormat;

    public LogViewerViewModel(string path, ILogSession session, string preview, Func<LogFormatOptions, Task>? applyFormat = null, AnnotationStore? annotationStore = null, Func<LogViewerViewModel, CancellationToken, Task<bool>>? reopen = null, LogSource? source = null)
    {
        Source = source ?? LogSource.Local(path);
        _session = session;
        _applyFormat = applyFormat;
        _reopen = reopen;
        Filter = new FilterViewModel(session, () => Progress.LineCount, RefreshFilterAsync, () => { if (!Progress.IsComplete && !IsIndexing) _ = IndexAsync(); }, PauseFollow);
        Timeline = new TimelineViewModel(session, NavigateOriginalAsync, PauseFollow);
        Search = new SearchViewModel(session, NavigateToMatchAsync, PauseFollow);
        Annotations = new AnnotationViewModel(Source.OriginalPath, Source.IsMerged ? null : annotationStore, NavigateOriginalAsync, RefreshAnnotations, Source.Member?.Identity);
        Search.MatchesChanged += (_, _) => RefreshHighlights();
        EncodingChoice = session.Options.Encoding;
        LineModeChoice = session.Options.LineMode;
        Preview = preview.Length == 0 ? Strings.Log_EmptyFile : LogFormat.DisplayPreview(preview, session.Options.LineMode);
    }

    internal LogSource Source { get; }
    public string Path => Source.DisplayPath;
    public string PathDetails => Source.PathDetails;
    public bool IsSnapshot => Source.IsSnapshot;
    public bool CanFollow => !IsSnapshot;
    public bool CanChangeFormat => !Source.IsMerged;
    internal double HorizontalOffset { get; set; }
    public LogFormatOptions OpenOptions => _session.Options;
    public SearchViewModel Search { get; }
    public TimelineViewModel Timeline { get; }
    public FilterViewModel Filter { get; }
    public AnnotationViewModel Annotations { get; }
    public event EventHandler? SearchMatchNavigated;
    public string Name => Source.Name;
    public string Size => string.Format(Strings.Log_FileSize, _session.Length);
    public IReadOnlyList<FormatChoice<LogEncoding>> EncodingChoices => LogFormat.Encodings;
    public IReadOnlyList<FormatChoice<LogLineMode>> LineModeChoices => LogFormat.LineModes;
    public string FormatDescription => LogFormat.Describe(_session.Format, _session.Options, Progress.DetectedEndings);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyFormatCommand))]
    public partial LogEncoding EncodingChoice { get; set; }
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyFormatCommand))]
    public partial LogLineMode LineModeChoice { get; set; }

    [ObservableProperty]
    public partial string Preview { get; private set; }
    [ObservableProperty]
    public partial bool IsIndexing { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressPercent))]
    [NotifyPropertyChangedFor(nameof(HasIndexedLines))]
    [NotifyPropertyChangedFor(nameof(ScrollMaximum))]
    [NotifyPropertyChangedFor(nameof(ScrollPosition))]
    [NotifyPropertyChangedFor(nameof(FormatDescription))]
    public partial IndexProgress Progress { get; private set; }
    [ObservableProperty]
    public partial string? IndexStatus { get; private set; }
    [ObservableProperty]
    public partial string? IndexError { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLongLines))]
    [NotifyPropertyChangedFor(nameof(SliceScrollMaximum))]
    [NotifyPropertyChangedFor(nameof(SliceScrollPosition))]
    [NotifyPropertyChangedFor(nameof(SliceDescription))]
    public partial IReadOnlyList<LogLine> VisibleLines { get; private set; } = [];
    [ObservableProperty]
    public partial IReadOnlyList<HighlightedLine> DisplayRows { get; private set; } = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SliceScrollPosition))]
    [NotifyPropertyChangedFor(nameof(SliceDescription))]
    public partial ulong SliceOffset { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollPosition))]
    public partial ulong TopLine { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollMaximum))]
    [NotifyPropertyChangedFor(nameof(ScrollPosition))]
    public partial int ViewportLineCount { get; private set; } = 40;
    [ObservableProperty]
    public partial string JumpLine { get; set; } = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNavigationError))]
    public partial string? NavigationError { get; private set; }
    public bool HasNavigationError => !string.IsNullOrEmpty(NavigationError);

    public double ProgressPercent => _session.Length == 0 ? 100 : 100d * Progress.BytesScanned / _session.Length;
    public bool HasIndexedLines => Progress.LineCount != 0;
    private ulong DisplayCount => Filter.IsActive ? Filter.Count : Progress.LineCount;
    public ulong MaximumTopLine => DisplayCount > (ulong)ViewportLineCount ? DisplayCount - (ulong)ViewportLineCount : 0;
    // WPF's scrollbar uses doubles. Whole line offsets fit exactly up to 2^53; above that use a
    // scaled thumb while keyboard and jump navigation continue using exact 64-bit line numbers.
    private const double MaxExactScrollRange = 1L << 53;
    public double ScrollMaximum => Math.Min(MaximumTopLine, MaxExactScrollRange);
    public double ScrollPosition => MaximumTopLine <= MaxExactScrollRange
        ? TopLine : (double)TopLine / MaximumTopLine * ScrollMaximum;
    private ulong MaximumSliceOffset => SliceLimit(VisibleLines);
    public bool HasLongLines => MaximumSliceOffset > 0;
    public double SliceScrollMaximum => Math.Min(MaximumSliceOffset, MaxExactScrollRange);
    public double SliceScrollPosition => MaximumSliceOffset <= MaxExactScrollRange
        ? SliceOffset : (double)SliceOffset / MaximumSliceOffset * SliceScrollMaximum;
    public string SliceDescription => string.Format(Strings.Log_LongLineOffset, SliceOffset, MaximumSliceOffset + (HasLongLines ? 1UL : 0UL));
    public int SliceSize => LogSession.LineSliceBytes;

    [ObservableProperty] public partial bool IsStructured { get; set; }
    [ObservableProperty] public partial IReadOnlyList<string> StructuredFields { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<StructuredRow> StructuredLines { get; private set; } = [];

    internal void SetStructuredFields(IReadOnlyList<string> fields)
    {
        StructuredFields = fields;
        IsStructured = true;
        RefreshStructured();
    }

    partial void OnIsStructuredChanged(bool value)
    {
        if (value && StructuredFields.Count == 0) StructuredFields = StructuredRows.Discover(VisibleLines);
        RefreshStructured();
    }

    private void RefreshStructured() => StructuredLines = IsStructured
        ? DisplayRows.Select(row => StructuredRows.Project(row.Line, StructuredFields) with { Highlight = row }).ToArray() : [];

    partial void OnDisplayRowsChanged(IReadOnlyList<HighlightedLine> value) => RefreshStructured();

    internal async Task ExportAsync(string destination, ulong first, ulong last, bool filtered,
        IProgress<double> progress, CancellationToken token)
    {
        PauseFollow();
        if (filtered && (!Filter.IsActive || Filter.IsScanning || Filter.Error is not null || Filter.Percent < 100 || !Progress.IsComplete))
            throw new System.IO.IOException(Strings.Export_FilterIncomplete);
        var count = filtered ? Filter.Count : Progress.LineCount;
        var emptyFilter = filtered && count == 0 && first == 1 && last == 0;
        if (!emptyFilter && (first == 0 || last < first || last > count))
            throw new System.IO.IOException(Strings.Export_InvalidRange);
        if (string.Equals(System.IO.Path.GetFullPath(destination), Source.OriginalPath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(System.IO.Path.GetFullPath(destination), Source.BackingPath, StringComparison.OrdinalIgnoreCase))
            throw new System.IO.IOException(Strings.Export_SourceChanged);
        await LogTransfer.ExportAsync(destination, filtered ? Filter.ReadPageAsync : ReadRawPageAsync,
            first - 1, emptyFilter ? 0 : last - first + 1, progress, token);
    }

    internal Task<string> ExcerptAsync(ulong first, ulong last, CancellationToken token)
    {
        PauseFollow();
        if (first == 0 || last < first || last > Progress.LineCount)
            throw new System.IO.IOException(Strings.Export_InvalidRange);
        return LogTransfer.ExcerptAsync(PathDetails, ReadRawPageAsync, first, last - first + 1, token);
    }

    private Task<IReadOnlyList<LogLine>> ReadRawPageAsync(ulong start, int count, ulong offset, CancellationToken token) =>
        _session.ReadLinesAsync(start, count, token, offset);

    partial void OnVisibleLinesChanged(IReadOnlyList<LogLine> value)
    {
        if (IsStructured && StructuredFields.Count == 0) StructuredFields = StructuredRows.Discover(value);
        DisplayRows = Decorate(value.Select(line => new HighlightedLine(line, [])));
        if (Search.ResultCount != 0) RefreshHighlights();
    }

    private IReadOnlyList<HighlightedLine> Decorate(IEnumerable<HighlightedLine> lines) => lines.Select(row =>
        row with { Rule = Annotations.Match(row.Line), Annotation = Annotations.AnnotationFor(row.Line.Number) }).ToArray();

    private void RefreshAnnotations() => DisplayRows = Decorate(DisplayRows);

    private async void RefreshHighlights()
    {
        _highlighting?.Cancel();
        if (_disposed) return;
        using var operation = new CancellationTokenSource();
        _highlighting = operation;
        try
        {
            var highlighted = await Search.HighlightAsync(VisibleLines, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            DisplayRows = Decorate(highlighted);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException error) { if (!operation.IsCancellationRequested) Search.ReportError(error.Message); }
        finally { if (ReferenceEquals(_highlighting, operation)) _highlighting = null; }
    }

    private async Task NavigateToMatchAsync(SearchMatch match, CancellationToken token)
    {
        PauseFollow();
        if (match.LineNumber > Progress.LineCount && !IsIndexing && !Progress.IsComplete)
            _ = IndexAsync();
        while (match.LineNumber > Progress.LineCount && IsIndexing)
            await Task.Delay(25, token);
        token.ThrowIfCancellationRequested();
        if (match.LineNumber > Progress.LineCount)
            throw new CoreException(IndexError ?? Strings.Search_IndexUnavailable);
        var target = await LocateOriginalAsync(match.LineNumber, token) ?? throw new CoreException(Strings.Filter_LineUnavailable);
        await NavigateAsync(target);
        token.ThrowIfCancellationRequested();
        var row = VisibleLines.FirstOrDefault(line => line.Number == match.LineNumber);
        if (row is null) return;
        var desired = row.ByteLength > LogSession.LineSliceBytes &&
            match.ByteOffset + Math.Min(match.ByteLength, (ulong)LogSession.LineSliceBytes) > LogSession.LineSliceBytes ? match.ByteOffset : 0;
        if (SliceOffset != desired)
        {
            SliceOffset = desired;
            await NavigateAsync(target);
            token.ThrowIfCancellationRequested();
        }
        SearchMatchNavigated?.Invoke(this, EventArgs.Empty);
    }

    private bool CanApplyFormat() => !_disposed && _applyFormat is not null &&
        new LogFormatOptions(EncodingChoice, LineModeChoice) != _session.Options;

    [RelayCommand(CanExecute = nameof(CanApplyFormat))]
    private Task ApplyFormatAsync() => _applyFormat?.Invoke(new(EncodingChoice, LineModeChoice)) ?? Task.CompletedTask;

    public Task IndexAsync() => IndexWithCancellationAsync(CancellationToken.None);

    internal async Task IndexWithCancellationAsync(CancellationToken token)
    {
        if (_disposed || _indexing is not null)
            return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        _indexing = operation;
        IsIndexing = true;
        IndexError = null;
        IndexStatus = Strings.Log_IndexStarting;
        var timer = Stopwatch.StartNew();
        IndexProgress progress;
        try
        {
            do
            {
                progress = await _session.IndexNextAsync(operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (progress.IsComplete || Progress.BytesScanned == 0 || timer.ElapsedMilliseconds >= 50)
                {
                    Progress = progress;
                    IndexStatus = string.Format(progress.IsComplete ? Strings.Log_IndexComplete : Strings.Log_IndexProgress, progress.LineCount);
                    if (IsFollowing) await NavigateAsync(MaximumTopLine);
                    else if (Filter.IsActive) await Filter.RefreshAvailableAsync();
                    else if ((int)Math.Min((ulong)ViewportLineCount, progress.LineCount - Math.Min(TopLine, progress.LineCount)) > VisibleLines.Count)
                        await NavigateAsync(TopLine);
                    timer.Restart();
                }
            } while (!progress.IsComplete);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            IndexStatus = Strings.Log_IndexCancelled;
        }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException ex)
        {
            if (!operation.IsCancellationRequested)
                IndexError = ex.Message;
        }
        finally
        {
            _indexing = null;
            IsIndexing = false;
        }
    }

    [RelayCommand]
    private void CancelIndex() { PauseFollow(); _indexing?.Cancel(); }

    public Task ResizeViewportAsync(int visibleLines)
    {
        var count = Math.Clamp(visibleLines, 1, 512);
        if (count == ViewportLineCount)
            return Task.CompletedTask;
        ViewportLineCount = count;
        return NavigateAsync(IsFollowing ? MaximumTopLine : TopLine);
    }

    public Task ScrollToAsync(double position)
    {
        PauseFollow();
        var value = Math.Clamp(position, 0, ScrollMaximum);
        var line = MaximumTopLine <= MaxExactScrollRange
            ? (ulong)Math.Round(value)
            : value == ScrollMaximum ? MaximumTopLine : (ulong)(value / ScrollMaximum * MaximumTopLine);
        return NavigateAsync(line);
    }

    public Task MoveByAsync(int lines)
    {
        PauseFollow();
        var position = lines < 0
            ? TopLine - Math.Min(TopLine, (ulong)-(long)lines)
            : TopLine + Math.Min(MaximumTopLine - Math.Min(TopLine, MaximumTopLine), (ulong)lines);
        return NavigateAsync(position);
    }

    public Task ScrollLongLineAsync(double position)
    {
        PauseFollow();
        var value = Math.Clamp(position, 0, SliceScrollMaximum);
        SliceOffset = MaximumSliceOffset <= MaxExactScrollRange
            ? (ulong)Math.Round(value)
            : value == SliceScrollMaximum ? MaximumSliceOffset : (ulong)(value / SliceScrollMaximum * MaximumSliceOffset);
        return NavigateAsync(TopLine);
    }

    private static ulong SliceLimit(IReadOnlyList<LogLine> rows)
    {
        var length = rows.Count == 0 ? 0 : rows.Max(line => line.ByteLength);
        return length > LogSession.LineSliceBytes ? length - 1 : 0;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JumpToLineAsync()
    {
        PauseFollow();
        if (!ulong.TryParse(JumpLine, out var line) || line == 0 || line > Progress.LineCount)
        {
            NavigationError = string.Format(Strings.Log_InvalidLine, Progress.LineCount);
            return;
        }
        await NavigateOriginalAsync(line);
    }

    private Task<ulong?> LocateOriginalAsync(ulong line, CancellationToken token) => Filter.IsActive
        ? Filter.LocateAsync(line, token) : Task.FromResult<ulong?>(line - 1);

    public Task NavigateOriginalAsync(ulong line) => NavigateOriginalAsync(line, CancellationToken.None);

    public async Task NavigateOriginalAsync(ulong line, CancellationToken token)
    {
        PauseFollow();
        try
        {
            if (line > Progress.LineCount && !IsIndexing && !Progress.IsComplete) _ = IndexAsync();
            while (line > Progress.LineCount && IsIndexing && !_disposed) await Task.Delay(25, token);
            if (_disposed) return;
            if (line == 0 || line > Progress.LineCount) { NavigationError = string.Format(Strings.Log_InvalidLine, Progress.LineCount); return; }
            var target = await LocateOriginalAsync(line, token);
            token.ThrowIfCancellationRequested();
            if (target is null) { NavigationError = Strings.Filter_LineUnavailable; return; }
            await NavigateAsync(target.Value);
        }
        catch (CoreException error) { NavigationError = error.Message; }
    }

    private async Task RefreshFilterAsync(bool reset)
    {
        if (_disposed) return;
        if (reset) { _pageLoad?.Cancel(); VisibleLines = []; TopLine = 0; SliceOffset = 0; }
        OnPropertyChanged(nameof(ScrollMaximum));
        OnPropertyChanged(nameof(ScrollPosition));
        if (reset || VisibleLines.Count < (int)Math.Min((ulong)ViewportLineCount, DisplayCount - Math.Min(TopLine, DisplayCount)))
            await NavigateAsync(TopLine);
    }

    public async Task NavigateAsync(ulong requestedTop)
    {
        if (_disposed)
            return;
        TopLine = Math.Min(requestedTop, MaximumTopLine);
        NavigationError = null;
        _pageLoad?.Cancel();
        using var operation = new CancellationTokenSource();
        _pageLoad = operation;
        try
        {
            var count = (int)Math.Min((ulong)ViewportLineCount, DisplayCount - TopLine);
            var start = TopLine;
            var offset = SliceOffset;
            var rows = count == 0 ? [] : await ReadViewportAsync(start, count, offset, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            var limit = SliceLimit(rows);
            if (offset > limit)
            {
                offset = limit;
                rows = count == 0 ? [] : await ReadViewportAsync(start, count, offset, operation.Token);
            }
            operation.Token.ThrowIfCancellationRequested();
            SliceOffset = offset;
            _loadedSliceOffset = offset;
            VisibleLines = rows;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (operation.IsCancellationRequested) { }
        catch (CoreException ex)
        {
            if (!operation.IsCancellationRequested)
            {
                VisibleLines = [];
                NavigationError = ex.Message;
            }
        }
        finally
        {
            if (ReferenceEquals(_pageLoad, operation))
                _pageLoad = null;
        }
    }

    private async Task<IReadOnlyList<LogLine>> ReadViewportAsync(ulong start, int count, ulong offset, CancellationToken token)
    {
        // Reuse the overlapping part of the last loaded viewport. A small wheel movement needs
        // only the newly exposed lines, while a jump outside the page fetches a fresh viewport.
        if (Filter.IsActive) return await Filter.ReadPageAsync(start, count, offset, token);
        var cached = VisibleLines;
        if (cached.Count == 0 || _loadedSliceOffset != offset)
            return await _session.ReadLinesAsync(start, count, token, offset);
        var cachedStart = cached[0].Number - 1;
        var overlapStart = Math.Max(start, cachedStart);
        var overlapEnd = Math.Min(start + (ulong)count, cachedStart + (ulong)cached.Count);
        if (overlapStart >= overlapEnd)
            return await _session.ReadLinesAsync(start, count, token, offset);
        var rows = new List<LogLine>(count);
        if (overlapStart > start)
            rows.AddRange(await _session.ReadLinesAsync(start, (int)(overlapStart - start), token, offset));
        rows.AddRange(cached.Skip((int)(overlapStart - cachedStart)).Take((int)(overlapEnd - overlapStart)));
        var remaining = count - rows.Count;
        if (remaining > 0)
            rows.AddRange(await _session.ReadLinesAsync(overlapEnd, remaining, token, offset));
        return rows;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        PauseFollow();
        _highlighting?.Cancel();
        Search.Dispose();
        Timeline.Dispose();
        Filter.Dispose();
        _indexing?.Cancel();
        _pageLoad?.Cancel();
        _session.Dispose();
        Source.Dispose();
    }
}
