using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Resources;
using System.Diagnostics;
using System.Globalization;

namespace Cinder.App.Features.Timeline;

internal sealed partial class TimelineViewModel(ILogSession file, Func<ulong, CancellationToken, Task> navigate, Action? beginInspect = null) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _operation;
    private bool _disposed;
    [ObservableProperty] public partial bool IsVisible { get; private set; }
    [ObservableProperty] public partial bool IsScanning { get; private set; }
    [ObservableProperty] public partial string TargetTime { get; set; } = string.Empty;
    [ObservableProperty] public partial string? Status { get; private set; }
    [ObservableProperty] public partial string? Error { get; private set; }
    [ObservableProperty] public partial double Percent { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<TimelineBucket> Buckets { get; private set; } = [];
    [ObservableProperty] public partial string? IntervalDescription { get; private set; }

    [RelayCommand] private void Show() { beginInspect?.Invoke(); IsVisible = !IsVisible; }
    [RelayCommand] private void Cancel() => _operation?.Cancel();
    [RelayCommand(AllowConcurrentExecutions = true)] private Task ScanAsync() => RunAsync(null);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task JumpAsync()
    {
        if (!DateTimeOffset.TryParse(TargetTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
        { Error = Strings.Timeline_InvalidTime; return Task.CompletedTask; }
        return RunAsync((time.UtcTicks - DateTimeOffset.UnixEpoch.Ticks) / 10);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SelectBucketAsync(TimelineBucket? bucket)
    {
        if (_disposed || bucket is not { FirstLine: > 0 }) return;
        _operation?.Cancel();
        using var operation = new CancellationTokenSource();
        _operation = operation;
        IsScanning = false;
        try { await navigate(bucket.FirstLine, operation.Token); }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        finally { if (ReferenceEquals(_operation, operation)) _operation = null; }
    }

    private async Task RunAsync(long? target)
    {
        if (_disposed) return;
        beginInspect?.Invoke();
        _operation?.Cancel();
        using var operation = new CancellationTokenSource();
        _operation = operation;
        var token = operation.Token;
        IsScanning = true; Error = null; Percent = 0;
        Status = target.HasValue ? Strings.Timeline_Locating : Strings.Timeline_Scanning;
        var histogram = target.HasValue ? null : new TimelineHistogram();
        if (histogram is not null) { Buckets = []; IntervalDescription = null; }
        TimestampRecord? nearest = null;
        try
        {
            using var cursor = await file.CreateTimestampAsync(token);
            var timer = Stopwatch.StartNew();
            TimestampPage page;
            do
            {
                page = await cursor.StepAsync(token);
                token.ThrowIfCancellationRequested();
                foreach (var row in page.Records)
                {
                    histogram?.Add(row);
                    if (target is long desired && (nearest is null || Math.Abs(row.UnixMicros - desired) < Math.Abs(nearest.Value.UnixMicros - desired))) nearest = row;
                }
                if (page.IsComplete || timer.ElapsedMilliseconds >= 50)
                {
                    Percent = page.IsComplete || file.Length == 0 ? 100 : 100d * page.BytesScanned / file.Length;
                    if (histogram is not null) Publish(histogram);
                    timer.Restart();
                }
            } while (!page.IsComplete);
            if (histogram is not null) Status = histogram.Count == 0 ? Strings.Timeline_None : string.Format(Strings.Timeline_Complete, histogram.Count);
            else if (nearest is { } match)
            {
                await navigate(match.LineNumber, token);
                token.ThrowIfCancellationRequested();
                Status = string.Format(Strings.Timeline_Nearest, match.LineNumber);
            }
            else Status = Strings.Timeline_None;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (ReferenceEquals(_operation, operation)) { if (histogram is not null) Publish(histogram); Status = Strings.Timeline_Cancelled; }
        }
        catch (ObjectDisposedException) when (token.IsCancellationRequested) { }
        catch (CoreException error) { if (ReferenceEquals(_operation, operation)) Error = error.Message; }
        finally { if (ReferenceEquals(_operation, operation)) { _operation = null; IsScanning = false; } }
    }

    private void Publish(TimelineHistogram histogram)
    {
        Buckets = histogram.Rows();
        IntervalDescription = string.Format(Strings.Timeline_Interval, TimeSpan.FromTicks(histogram.Interval * 10).TotalMinutes);
    }

    public void Invalidate()
    {
        _operation?.Cancel(); _operation = null;
        IsScanning = false; Buckets = []; IntervalDescription = null; Percent = 0; Status = null; Error = null;
    }

    public void Dispose() { _disposed = true; Invalidate(); }
}
