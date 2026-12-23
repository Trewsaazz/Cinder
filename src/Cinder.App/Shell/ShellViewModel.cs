using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Annotations;
using Cinder.App.Features.Archives;
using Cinder.App.Features.Merge;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Shell;

internal sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly ILogSessionFactory _sessions;
    private readonly IDialogService _dialogs;
    private readonly IRecentFilesStore _recentFilesStore;
    private readonly AnnotationStore? _annotationStore;
    private readonly ObservableCollection<LogViewerViewModel> _documents = [];
    private readonly Dictionary<LogViewerViewModel, CancellationTokenSource> _replacements = [];
    private CancellationTokenSource? _opening;
    private CancellationTokenSource? _restoringSession;
    private readonly HashSet<TaskCompletionSource> _pendingPreparations = [];
    private bool _closing;
    private bool _changingDocuments;
    private bool _recentBeforeSplit = true;
    private bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocument))]
    [NotifyCanExecuteChangedFor(nameof(FindCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseDocumentCommand))]
    public partial LogViewerViewModel? Document { get; private set; }
    [ObservableProperty]
    public partial LogViewerViewModel? LeftDocument { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSplit))]
    [NotifyPropertyChangedFor(nameof(SplitAction))]
    public partial LogViewerViewModel? RightDocument { get; private set; }
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelOpenCommand))]
    public partial bool IsOpening { get; private set; }
    [ObservableProperty]
    public partial string? OpeningStatus { get; private set; }

    private bool CanCancelOpen() => IsOpening;
    [RelayCommand(CanExecute = nameof(CanCancelOpen))]
    private void CancelOpen() => _opening?.Cancel();
    [ObservableProperty]
    public partial bool ShowRecentFiles { get; set; } = true;

    partial void OnRightDocumentChanged(LogViewerViewModel? oldValue, LogViewerViewModel? newValue)
    {
        if (oldValue is null && newValue is not null)
        {
            _recentBeforeSplit = ShowRecentFiles;
            ShowRecentFiles = false;
        }
        else if (oldValue is not null && newValue is null)
            ShowRecentFiles = _recentBeforeSplit;
    }

    public bool HasDocument => Document is not null;
    public bool HasSplit => RightDocument is not null;
    public bool IsLeftActive => HasSplit && ReferenceEquals(Document, LeftDocument);
    public bool IsRightActive => HasSplit && ReferenceEquals(Document, RightDocument);
    public string SplitAction => HasSplit ? Strings.Log_EndSplit : Strings.Log_SplitView;
    public ReadOnlyObservableCollection<LogViewerViewModel> Documents { get; }
    public ObservableCollection<string> RecentFiles { get; }
    public IReadOnlyDictionary<string, ICommand> Commands { get; }

    public ShellViewModel(ILogSessionFactory sessions, IDialogService dialogs, IRecentFilesStore recentFilesStore, AnnotationStore? annotationStore = null)
    {
        _sessions = sessions;
        _dialogs = dialogs;
        _recentFilesStore = recentFilesStore;
        _annotationStore = annotationStore;
        Documents = new(_documents);
        RecentFiles = new(recentFilesStore.Load());
        Commands = new Dictionary<string, ICommand>
        {
            ["file.open"] = OpenFileCommand,
            ["file.close"] = CloseDocumentCommand,
            ["file.merge"] = MergeFilesCommand,
            ["log.find"] = FindCommand,
            ["log.split"] = ToggleSplitCommand,
            ["app.preferences"] = PreferencesCommand,
        };
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OpenFileAsync() => OpenPathsAsync(_dialogs.SelectLogFiles());

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task MergeFilesAsync() => MergePathsAsync(_dialogs.SelectLogFiles(forMerge: true));

    internal async Task MergePathsAsync(IReadOnlyList<string> paths)
    {
        if (_disposed || _closing || paths.Count == 0) return;
        string[] fullPaths;
        try
        {
            fullPaths = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception ex) when (IsOpenError(ex))
        {
            ErrorMessage = string.Format(Strings.Merge_Error, ex.Message);
            return;
        }
        if (fullPaths.Length < 2)
        {
            ErrorMessage = Strings.Merge_SelectTwo;
            return;
        }

        _opening?.Cancel();
        using var operation = new CancellationTokenSource();
        _opening = operation;
        var preparation = TrackPreparation();
        IsOpening = true;
        ErrorMessage = null;
        OpeningStatus = Strings.Merge_Preparing;
        var progress = OpeningProgress(operation);
        var sources = new List<LogSource>();
        LogViewerViewModel? opened = null;
        try
        {
            foreach (var path in fullPaths)
            {
                operation.Token.ThrowIfCancellationRequested();
                OpeningStatus = string.Format(Strings.Merge_PreparingSource, path);
                var source = await ArchiveLoader.PrepareAsync(path, _dialogs.SelectArchiveMember, progress, operation.Token);
                if (source is null) return;
                sources.Add(source);
            }
            using var output = await TimestampMerge.MergeAsync(sources, _sessions, progress, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            opened = await CreateDocumentAsync(output, new(LogEncoding.Utf8, LogLineMode.Auto), operation.Token);
            if (operation.IsCancellationRequested || _disposed)
            {
                opened.Dispose();
                opened = null;
                return;
            }
            AddDocument(opened);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) when (IsOpenError(ex))
        {
            if (!operation.IsCancellationRequested)
                ErrorMessage = string.Format(Strings.Merge_Error, ex.Message);
        }
        finally
        {
            foreach (var source in sources) source.Dispose();
            if (ReferenceEquals(_opening, operation))
            {
                _opening = null;
                OpeningStatus = null;
                IsOpening = false;
            }
            FinishPreparation(preparation);
        }
        if (opened is not null) await opened.IndexAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OpenRecentAsync(string? path) => path is null ? Task.CompletedTask : OpenPathAsync(path);

    [RelayCommand]
    private void Preferences() => _dialogs.ShowPreferences();

    private bool CanFind() => Document is not null;

    [RelayCommand(CanExecute = nameof(CanFind))]
    private void Find() => Document?.Search.Show();

    public void SelectDocument(LogViewerViewModel document)
    {
        if (_changingDocuments || _disposed || !_documents.Contains(document)) return;
        if (ReferenceEquals(document, LeftDocument) || ReferenceEquals(document, RightDocument))
            Document = document;
        else if (IsRightActive)
        {
            RightDocument = document;
            Document = document;
        }
        else
        {
            LeftDocument = document;
            Document = document;
        }
        NotifyActivePane();
    }

    private void NotifyActivePane()
    {
        OnPropertyChanged(nameof(IsLeftActive));
        OnPropertyChanged(nameof(IsRightActive));
    }

    private bool CanToggleSplit() => _documents.Count >= 2;

    [RelayCommand(CanExecute = nameof(CanToggleSplit))]
    private void ToggleSplit()
    {
        if (Document is not { } active) return;
        if (HasSplit)
        {
            RightDocument = null;
            LeftDocument = active;
        }
        else
            RightDocument = _documents.Last(document => !ReferenceEquals(document, active));
        NotifyActivePane();
    }

    private bool CanCloseDocument(LogViewerViewModel? document) =>
        (document ?? Document) is { } target && _documents.Contains(target);

    [RelayCommand(CanExecute = nameof(CanCloseDocument))]
    private void CloseDocument(LogViewerViewModel? document)
    {
        document ??= Document;
        if (document is null || !_documents.Contains(document)) return;
        var index = _documents.IndexOf(document);
        if (_replacements.TryGetValue(document, out var replacement)) replacement.Cancel();
        _changingDocuments = true;
        try
        {
            _documents.RemoveAt(index);
            if (ReferenceEquals(document, LeftDocument))
            {
                LeftDocument = RightDocument ?? (_documents.Count == 0 ? null : _documents[Math.Min(index, _documents.Count - 1)]);
                RightDocument = null;
                Document = LeftDocument;
            }
            else if (ReferenceEquals(document, RightDocument))
            {
                RightDocument = null;
                Document = LeftDocument;
            }
            document.Dispose();
        }
        finally { _changingDocuments = false; }
        NotifyDocumentsChanged();
    }

    private void NotifyDocumentsChanged()
    {
        OnPropertyChanged(nameof(Document));
        NotifyActivePane();
        ToggleSplitCommand.NotifyCanExecuteChanged();
        CloseDocumentCommand.NotifyCanExecuteChanged();
    }

    public Task OpenPathAsync(string path, LogFormatOptions options = default) => OpenPathsAsync([path], options);

    public Task OpenPathsAsync(IReadOnlyList<string> paths, LogFormatOptions options = default) =>
        OpenPathsCoreAsync(paths, options, null, false, CancellationToken.None);

    private async Task OpenPathsCoreAsync(IReadOnlyList<string> paths, LogFormatOptions options,
        string? savedMember, bool restoring, CancellationToken token)
    {
        if (_disposed || _closing || paths.Count == 0) return;
        _opening?.Cancel();
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        _opening = operation;
        var preparation = TrackPreparation();
        IsOpening = true;
        ErrorMessage = null;
        OpeningStatus = Strings.Log_Opening;
        var progress = OpeningProgress(operation);
        var indexing = new List<Task>();
        try
        {
            foreach (var requestedPath in paths)
            {
                operation.Token.ThrowIfCancellationRequested();
                try
                {
                    var path = Path.GetFullPath(requestedPath);
                    OpeningStatus = Strings.Log_Opening;
                    using var source = await ArchiveLoader.PrepareAsync(path, restoring
                            ? (_, members) => members.FirstOrDefault(member => member.Identity == savedMember)
                            : _dialogs.SelectArchiveMember, progress, operation.Token,
                        member => _documents.FirstOrDefault(document => document.Source.Matches(path, member))?.Source);
                    operation.Token.ThrowIfCancellationRequested();
                    if (source is null) continue;
                    if (restoring && source.Member?.Identity != savedMember)
                        throw new IOException(Strings.Archive_InvalidMember);
                    if (_documents.FirstOrDefault(document => document.Source.Matches(path, source.Member)) is { } existing)
                    {
                        SelectDocument(existing);
                        Remember(path);
                        continue;
                    }
                    var opened = await CreateDocumentAsync(source, options, operation.Token);
                    if (operation.IsCancellationRequested || _disposed)
                    {
                        opened.Dispose();
                        operation.Token.ThrowIfCancellationRequested();
                        return;
                    }
                    AddDocument(opened);
                    indexing.Add(opened.IndexWithCancellationAsync(operation.Token));
                    Remember(path);
                }
                catch (Exception ex) when (IsOpenError(ex))
                {
                    if (!operation.IsCancellationRequested)
                        ErrorMessage = string.Format(Strings.Log_OpenError, requestedPath, ex.Message);
                }
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_opening, operation))
            {
                _opening = null;
                OpeningStatus = null;
                IsOpening = false;
            }
            FinishPreparation(preparation);
        }
        await Task.WhenAll(indexing);
    }

    internal SavedSession CaptureSession()
    {
        var tabs = _documents.Where(document => !document.Source.IsMerged).ToArray();
        return new(tabs.Select(document => new SavedTab(document.Source.OriginalPath, document.Source.Member?.Identity,
            document.OpenOptions, document.TopLine, document.SliceOffset, document.Filter.ActiveDefinition,
            document.IsStructured ? document.StructuredFields.ToArray() : null)).ToArray(),
            Array.IndexOf(tabs, LeftDocument), Array.IndexOf(tabs, RightDocument), Array.IndexOf(tabs, Document),
            HasSplit ? _recentBeforeSplit : ShowRecentFiles);
    }

    [ObservableProperty] public partial bool IsRestoringSession { get; private set; }

    [RelayCommand] private void CancelSession() => _restoringSession?.Cancel();

    internal async Task RestoreSessionAsync(SavedSession session)
    {
        if (!SessionFile.IsValid(session)) throw new IOException(Strings.Session_Invalid);
        if (_restoringSession is not null || _closing || _disposed) return;
        using var operation = new CancellationTokenSource();
        _restoringSession = operation;
        IsRestoringSession = true;
        var preparation = TrackPreparation();
        var restored = new LogViewerViewModel?[session.Tabs.Length];
        var missing = new List<string>();
        try
        {
            for (var index = 0; index < session.Tabs.Length; index++)
            {
                operation.Token.ThrowIfCancellationRequested();
                var tab = session.Tabs[index];
                await OpenPathsCoreAsync([tab.Path], tab.Format, tab.ArchiveMember, restoring: true, token: operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                var document = _documents.FirstOrDefault(item => !item.Source.IsMerged &&
                    string.Equals(item.Source.OriginalPath, tab.Path, StringComparison.OrdinalIgnoreCase) &&
                    item.Source.Member?.Identity == tab.ArchiveMember);
                if (document is null) { missing.Add(tab.Path); continue; }
                if (document.OpenOptions != tab.Format)
                {
                    if (!await ReplaceAsync(document, tab.Format, false, operation.Token))
                    { missing.Add(tab.Path); continue; }
                    var member = document.Source.Member;
                    document = _documents.FirstOrDefault(item => item.Source.Matches(tab.Path, member));
                    if (document is null) { missing.Add(tab.Path); continue; }
                }
                if (tab.Filter is { } filter) await document.Filter.RestoreAsync(filter, operation.Token);
                else if (document.Filter.IsActive) await document.Filter.ClearCommand.ExecuteAsync(null);
                if (tab.JsonFields is { } fields) document.SetStructuredFields(fields);
                else document.IsStructured = false;
                await document.NavigateAsync(tab.TopLine);
                await document.ScrollLongLineAsync(tab.SliceOffset);
                if (_documents.Contains(document)) restored[index] = document;
                else missing.Add(tab.Path);
            }
            LogViewerViewModel? At(int index) => index >= 0 && restored[index] is { } tab && _documents.Contains(tab) ? tab : null;
            var left = At(session.Left) ?? At(session.Active) ?? restored.FirstOrDefault(item => item is not null && _documents.Contains(item));
            if (left is not null)
            {
                RightDocument = null;
                LeftDocument = left;
                ShowRecentFiles = session.ShowRecent;
                var right = At(session.Right);
                if (right is not null && right != left) RightDocument = right;
                Document = At(session.Active) is { } active && (active == left || active == RightDocument) ? active : left;
                NotifyActivePane();
            }
            ErrorMessage = missing.Count == 0 ? null : string.Format(Strings.Session_Missing, string.Join(", ", missing));
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { ErrorMessage = Strings.Session_Cancelled; }
        finally
        {
            _restoringSession = null;
            IsRestoringSession = false;
            FinishPreparation(preparation);
        }
    }

    private IProgress<string> OpeningProgress(CancellationTokenSource operation) => new Progress<string>(message =>
    {
        if (!_disposed && ReferenceEquals(_opening, operation) && !operation.IsCancellationRequested)
            OpeningStatus = message;
    });

    private void AddDocument(LogViewerViewModel document)
    {
        _changingDocuments = true;
        try { _documents.Add(document); }
        finally { _changingDocuments = false; }
        SelectDocument(document);
        NotifyDocumentsChanged();
    }

    private async Task<LogViewerViewModel> CreateDocumentAsync(LogSource source, LogFormatOptions options, CancellationToken token)
    {
        var retained = source.Retain();
        ILogSession? candidate = null;
        try
        {
            candidate = await _sessions.OpenAsync(source.BackingPath, token, options);
            candidate.RetainBackingFile(source);
            var preview = await candidate.ReadPreviewAsync(token);
            token.ThrowIfCancellationRequested();
            LogViewerViewModel? opened = null;
            opened = new(source.OriginalPath, candidate, preview,
                source.IsMerged ? null : format => ReplaceAsync(opened!, format, false, CancellationToken.None),
                _annotationStore, OpenReplacementAsync, retained);
            return opened;
        }
        catch
        {
            candidate?.Dispose();
            retained.Dispose();
            throw;
        }
    }

    private Task<bool> OpenReplacementAsync(LogViewerViewModel document, CancellationToken token) =>
        ReplaceAsync(document, document.OpenOptions, true, token);

    private async Task<bool> ReplaceAsync(LogViewerViewModel previous, LogFormatOptions options, bool following, CancellationToken token)
    {
        if (_disposed || _closing || !_documents.Contains(previous)) return false;
        if (_replacements.TryGetValue(previous, out var pending))
        {
            if (following) return false;
            pending.Cancel();
        }
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        _replacements[previous] = operation;
        var preparation = TrackPreparation();
        LogViewerViewModel? opened = null;
        LogViewerViewModel? adopted = null;
        try
        {
            if (!following) ErrorMessage = null;
            opened = await CreateDocumentAsync(previous.Source, options, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (_disposed || _closing || !_documents.Contains(previous)) return false;

            var replacement = opened;
            _changingDocuments = true;
            try
            {
                _documents[_documents.IndexOf(previous)] = replacement;
                if (ReferenceEquals(LeftDocument, previous)) LeftDocument = replacement;
                if (ReferenceEquals(RightDocument, previous)) RightDocument = replacement;
                if (ReferenceEquals(Document, previous)) Document = replacement;
                opened = null;
                previous.Dispose();
            }
            finally { _changingDocuments = false; }
            NotifyDocumentsChanged();
            adopted = replacement;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { return false; }
        catch (Exception ex) when (IsOpenError(ex))
        {
            if (!operation.IsCancellationRequested)
                ErrorMessage = string.Format(Strings.Log_OpenError, previous.Path, ex.Message);
            return false;
        }
        finally
        {
            opened?.Dispose();
            if (_replacements.TryGetValue(previous, out var current) && ReferenceEquals(current, operation))
                _replacements.Remove(previous);
            FinishPreparation(preparation);
        }
        if (adopted is null) return false;
        if (following) adopted.StartFollowing(replaced: true);
        else await adopted.IndexWithCancellationAsync(operation.Token);
        return true;
    }

    private TaskCompletionSource TrackPreparation()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingPreparations.Add(completion);
        return completion;
    }

    private void FinishPreparation(TaskCompletionSource completion)
    {
        _pendingPreparations.Remove(completion);
        completion.TrySetResult();
    }

    internal bool HasPendingPreparations => _pendingPreparations.Count != 0;

    // Window shutdown must let cancellation release any staged archive, merge output or replacement.
    internal Task CancelPreparationsAsync()
    {
        _closing = true;
        _restoringSession?.Cancel();
        _opening?.Cancel();
        foreach (var operation in _replacements.Values.ToArray()) operation.Cancel();
        return Task.WhenAll(_pendingPreparations.Select(completion => completion.Task).ToArray());
    }

    private static bool IsOpenError(Exception ex) =>
        ex is CoreException or ArgumentException or NotSupportedException or IOException or InvalidDataException or UnauthorizedAccessException;

    private void Remember(string path)
    {
        var existing = RecentFiles.FirstOrDefault(item => StringComparer.OrdinalIgnoreCase.Equals(item, path));
        if (existing is not null)
            RecentFiles.Remove(existing);
        RecentFiles.Insert(0, path);
        while (RecentFiles.Count > RecentFilesStore.Limit)
            RecentFiles.RemoveAt(RecentFiles.Count - 1);
        _recentFilesStore.Save(RecentFiles.ToArray());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _restoringSession?.Cancel();
        _opening?.Cancel();
        foreach (var operation in _replacements.Values.ToArray()) operation.Cancel();
        foreach (var document in _documents) document.Dispose();
        _documents.Clear();
        LeftDocument = RightDocument = Document = null;
    }
}
