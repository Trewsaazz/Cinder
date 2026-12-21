using Cinder.App.Features.Annotations;
using System.Windows;
using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;

namespace Cinder.App;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;

    public MainWindow() : this(new ShellViewModel(new LogSessionFactory(), new DialogService(), new RecentFilesStore(), new AnnotationStore())) { }

    internal MainWindow(ShellViewModel shell)
    {
        _shell = shell;
        InitializeComponent();
        DataContext = shell;
    }

    internal Task OpenPathAsync(string path) => _shell.OpenPathAsync(path);

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDroppedPath(e.Data) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        await OpenDroppedFileAsync(e.Data);
    }

    internal Task OpenDroppedFileAsync(IDataObject data) => GetDroppedPath(data) is { } path
        ? OpenPathAsync(path) : Task.CompletedTask;

    private static string? GetDroppedPath(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths ? paths[0] : null;

    protected override void OnClosed(EventArgs e)
    {
        _shell.Dispose();
        base.OnClosed(e);
    }
}
