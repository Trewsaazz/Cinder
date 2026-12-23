using Cinder.App.Features.Annotations;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.ComponentModel;
using System.Windows.Threading;
using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;
using Cinder.App.Resources;
using Microsoft.Win32;
using System.IO;

namespace Cinder.App;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;
    private bool _waitingToClose;

    public MainWindow() : this(new ShellViewModel(new LogSessionFactory(), new DialogService(), new RecentFilesStore(), new AnnotationStore())) { }

    internal MainWindow(ShellViewModel shell)
    {
        _shell = shell;
        InitializeComponent();
        DataContext = shell;
        _shell.PropertyChanged += OnShellChanged;
        SyncSplit();
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.HasSplit)) SyncSplit();
    }

    private void SyncSplit()
    {
        LeftColumn.MinWidth = RightColumn.MinWidth = _shell.HasSplit ? 260 : 0;
        LeftColumn.Width = new GridLength(1, GridUnitType.Star);
        RightColumn.Width = _shell.HasSplit ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    private void OnTabSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, DocumentTabs) && DocumentTabs.SelectedItem is LogViewerViewModel document)
        {
            _shell.SelectDocument(document);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (IsLoaded && DocumentTabs.SelectedItem is { } item && DocumentTabs.ItemContainerGenerator.ContainerFromItem(item) is TabItem selected)
                    selected.BringIntoView();
            });
        }
    }

    private void OnPaneMouseDown(object sender, MouseButtonEventArgs e) => ActivatePane(sender);
    private void OnPaneKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => ActivatePane(sender);

    private void ActivatePane(object sender)
    {
        if (sender is ContentControl { Content: LogViewerViewModel document })
            _shell.SelectDocument(document);
    }

    private void OnLicense(object sender, RoutedEventArgs e) => (Application.Current as App)?.ShowLicenseDialog();

    private void OnSaveSession(object sender, RoutedEventArgs e)
    {
        var saved = _shell.CaptureSession();
        if (saved.Tabs.Length == 0) { MessageBox.Show(this, Strings.Session_NoTabs); return; }
        if (!SessionFile.IsValid(saved)) { MessageBox.Show(this, Strings.Session_Invalid); return; }
        var picker = new SaveFileDialog { Filter = "Cinder (*.cinder-session)|*.cinder-session", AddExtension = true };
        if (picker.ShowDialog(this) != true) return;
        try { AssertOutputPath(picker.FileName); SessionFile.Save(picker.FileName, saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message); }
        if (saved.Tabs.Length < _shell.Documents.Count) MessageBox.Show(this, Strings.Session_MergedSkipped);
    }

    internal void AssertOutputPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (_shell.Documents.Any(document =>
            string.Equals(full, document.Source.OriginalPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(full, document.Source.BackingPath, StringComparison.OrdinalIgnoreCase)))
            throw new IOException(Strings.Export_SourceChanged);
    }

    private async void OnRestoreSession(object sender, RoutedEventArgs e)
    {
        if (_shell.IsRestoringSession) return;
        var picker = new OpenFileDialog { Filter = "Cinder (*.cinder-session)|*.cinder-session" };
        if (picker.ShowDialog(this) != true) return;
        try { await _shell.RestoreSessionAsync(SessionFile.Load<SavedSession>(picker.FileName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message); }
    }

    internal Task OpenPathAsync(string path) => _shell.OpenPathAsync(path);
    internal Task OpenPathsAsync(IReadOnlyList<string> paths) => _shell.OpenPathsAsync(paths);

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDroppedPaths(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        await OpenDroppedFileAsync(e.Data);
    }

    internal Task OpenDroppedFileAsync(IDataObject data) => OpenPathsAsync(GetDroppedPaths(data));

    private static string[] GetDroppedPaths(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) as string[] ?? [];

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_shell.HasPendingPreparations)
        {
            e.Cancel = true;
            if (!_waitingToClose)
            {
                _waitingToClose = true;
                IsEnabled = false;
                _ = CloseAfterCancellationAsync();
            }
        }
        base.OnClosing(e);
    }

    private async Task CloseAfterCancellationAsync()
    {
        await _shell.CancelPreparationsAsync();
        await Dispatcher.InvokeAsync(Close, DispatcherPriority.Background);
    }

    protected override void OnClosed(EventArgs e)
    {
        _shell.PropertyChanged -= OnShellChanged;
        _shell.Dispose();
        base.OnClosed(e);
    }
}
