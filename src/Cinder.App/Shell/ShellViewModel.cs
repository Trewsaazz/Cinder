using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Annotations;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Shell;

internal sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly ILogSessionFactory _sessions;
    private readonly IDialogService _dialogs;
    private readonly IRecentFilesStore _recentFilesStore;
    private readonly AnnotationStore? _annotationStore;
    private CancellationTokenSource? _opening;
    private bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocument))]
    [NotifyCanExecuteChangedFor(nameof(FindCommand))]
    public partial LogViewerViewModel? Document { get; private set; }
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }
    [ObservableProperty]
    public partial bool IsOpening { get; private set; }

    public bool HasDocument => Document is not null;
    public ObservableCollection<string> RecentFiles { get; }
    public IReadOnlyDictionary<string, ICommand> Commands { get; }

    public ShellViewModel(ILogSessionFactory sessions, IDialogService dialogs, IRecentFilesStore recentFilesStore, AnnotationStore? annotationStore = null)
    {
        _sessions = sessions;
        _dialogs = dialogs;
        _recentFilesStore = recentFilesStore;
        _annotationStore = annotationStore;
        RecentFiles = new(recentFilesStore.Load());
        Commands = new Dictionary<string, ICommand>
        {
            ["file.open"] = OpenFileCommand,
            ["log.find"] = FindCommand,
            ["app.preferences"] = PreferencesCommand,
        };
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenFileAsync()
    {
        if (_dialogs.SelectLogFile() is { } path)
            await OpenPathAsync(path);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OpenRecentAsync(string? path) => path is null ? Task.CompletedTask : OpenPathAsync(path);

    [RelayCommand]
    private void Preferences() => _dialogs.ShowPreferences();

    private bool CanFind() => Document is not null;

    [RelayCommand(CanExecute = nameof(CanFind))]
    private void Find() => Document?.Search.Show();

    public async Task OpenPathAsync(string path, LogFormatOptions options = default) =>
        await OpenPathCoreAsync(path, options, null, CancellationToken.None);

    private Task<bool> OpenReplacementAsync(LogViewerViewModel document, CancellationToken token) =>
        OpenPathCoreAsync(document.Path, document.OpenOptions, document, token);

    private async Task<bool> OpenPathCoreAsync(string path, LogFormatOptions options, LogViewerViewModel? replacing, CancellationToken token)
    {
        if (_disposed || (replacing is not null && (!ReferenceEquals(Document, replacing) || _opening is not null)))
            return false;
        _opening?.Cancel();
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
        _opening = operation;
        IsOpening = true;
        ErrorMessage = null;
        ILogSession? candidate = null;
        LogViewerViewModel? opened = null;
        try
        {
            path = Path.GetFullPath(path);
            candidate = await _sessions.OpenAsync(path, operation.Token, options);
            var preview = await candidate.ReadPreviewAsync(operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (replacing is not null && !ReferenceEquals(Document, replacing)) return false;
            var previous = Document;
            opened = new(path, candidate, preview, format => OpenPathAsync(path, format), _annotationStore, OpenReplacementAsync);
            Document = opened;
            candidate = null;
            previous?.Dispose();
            Remember(path);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is CoreException or ArgumentException or NotSupportedException or IOException)
        {
            if (!operation.IsCancellationRequested)
                ErrorMessage = string.Format(Strings.Log_OpenError, path, ex.Message);
        }
        finally
        {
            candidate?.Dispose();
            if (ReferenceEquals(_opening, operation))
            {
                _opening = null;
                IsOpening = false;
            }
        }
        if (opened is null) return false;
        if (replacing is not null) opened.StartFollowing(replaced: true);
        else await opened.IndexAsync();
        return true;
    }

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
        _disposed = true;
        _opening?.Cancel();
        Document?.Dispose();
    }
}
