using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

internal sealed partial class LogViewerViewModel
{
    private CancellationTokenSource? _following;
    private Task _followLoop = Task.CompletedTask;
    private readonly Func<LogViewerViewModel, CancellationToken, Task<bool>>? _reopen;
    private bool _hasFollowed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowAction))]
    public partial bool IsFollowing { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFollowStatus))]
    public partial string? FollowStatus { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFollowWarning))]
    public partial string? FollowWarning { get; private set; }
    public bool HasFollowStatus => !string.IsNullOrEmpty(FollowStatus);
    public bool HasFollowWarning => !string.IsNullOrEmpty(FollowWarning);
    public string FollowAction => IsFollowing ? Strings.Live_Pause : _hasFollowed ? Strings.Live_Resume : Strings.Live_Follow;

    [RelayCommand(CanExecute = nameof(CanFollow))]
    private void ToggleFollow()
    {
        if (IsFollowing) PauseFollow();
        else StartFollowing();
    }

    public void StartFollowing(bool replaced = false)
    {
        if (_disposed || IsFollowing || !CanFollow) return;
        _hasFollowed = true;
        IsFollowing = true;
        FollowStatus = Strings.Live_Following;
        if (replaced) FollowWarning = Strings.Live_Reopened;
        var operation = new CancellationTokenSource();
        _following = operation;
        _followLoop = FollowLoopAsync(_followLoop, operation);
    }

    public void PauseFollow()
    {
        if (!IsFollowing) return;
        IsFollowing = false;
        FollowStatus = Strings.Live_Paused;
        _following?.Cancel();
    }

    private async Task FollowLoopAsync(Task previous, CancellationTokenSource operation)
    {
        var token = operation.Token;
        try
        {
            await previous;
            token.ThrowIfCancellationRequested();
            // Cancel pending result navigation before starting to follow the full file.
            Search.Invalidate();
            Timeline.Invalidate();
            if (Filter.IsActive || Filter.IsScanning) await Filter.ClearCommand.ExecuteAsync(null);
            token.ThrowIfCancellationRequested();
            while (!token.IsCancellationRequested && !_disposed)
            {
                try
                {
                    if (!IsIndexing)
                    {
                        var change = await _session.RefreshAsync(token);
                        if (_disposed) return;
                        if (change == FileChange.Appended)
                        {
                            _pageLoad?.Cancel();
                            _highlighting?.Cancel();
                            Search.Invalidate();
                            Filter.Invalidate();
                            Timeline.Invalidate();
                            _loadedSliceOffset = ulong.MaxValue;
                            SliceOffset = 0;
                            OnPropertyChanged(nameof(Size));
                            OnPropertyChanged(nameof(ProgressPercent));
                            Progress = Progress with { IsComplete = false };
                            await IndexAsync();
                            if (!_disposed) await NavigateAsync(IsFollowing ? MaximumTopLine : TopLine);
                        }
                        if (token.IsCancellationRequested) return;
                        switch (change)
                        {
                            case FileChange.Waiting:
                                FollowStatus = Strings.Live_Waiting;
                                break;
                            case FileChange.Replaced:
                                FollowStatus = Strings.Live_Replacing;
                                if (_reopen is not null && await _reopen(this, token)) return;
                                break;
                            default:
                                FollowStatus = Strings.Live_Following;
                                if (!Progress.IsComplete || Progress.BytesScanned != _session.Length) await IndexAsync();
                                if (!token.IsCancellationRequested && !_disposed && Progress.LineCount > 0 &&
                                    (VisibleLines.Count == 0 || TopLine != MaximumTopLine))
                                    await NavigateAsync(MaximumTopLine);
                                break;
                        }
                    }
                }
                catch (CoreException error) { if (!token.IsCancellationRequested) FollowStatus = string.Format(Strings.Live_Retry, error.Message); }
                await Task.Delay(TimeSpan.FromMilliseconds(500), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (token.IsCancellationRequested || _disposed) { }
        finally
        {
            if (ReferenceEquals(_following, operation))
            {
                _following = null;
                IsFollowing = false;
            }
            operation.Dispose();
        }
    }
}
