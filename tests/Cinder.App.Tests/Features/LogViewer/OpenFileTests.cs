using System.IO;
using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Shell;

namespace Cinder.App.Tests.Features.LogViewer;

public class OpenFileTests
{
    [Fact]
    public async Task OpenDialogAndRecentFiles_UseTheSameWorkflow()
    {
        var path = Path.Combine(Path.GetTempPath(), "sample.log");
        var dialog = new FakeDialogService { Selected = path };
        var factory = new FakeLogSessionFactory();
        var store = new FakeRecentFilesStore();
        using var shell = new ShellViewModel(factory, dialog, store);
        await shell.OpenFileCommand.ExecuteAsync(null);
        Assert.Equal(path, shell.Document!.Path);
        Assert.Contains("first", shell.Document.Preview);
        Assert.Equal([path], store.Load());

        var second = Path.Combine(Path.GetTempPath(), "other.log");
        await shell.OpenPathAsync(second);
        await shell.OpenRecentCommand.ExecuteAsync(path);
        Assert.Equal([path, second], store.Load());
        dialog.Selected = null;
        await shell.OpenFileCommand.ExecuteAsync(null);
        Assert.Equal(path, shell.Document.Path);
    }

    [Fact]
    public async Task FailedReplacement_LeavesTheCurrentDocumentOpen()
    {
        var session = new FakeLogSession();
        var factory = new FakeLogSessionFactory { Open = (_, _) => Task.FromResult<ILogSession>(session) };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        await shell.OpenPathAsync("good.log");
        factory.Open = (_, _) => Task.FromException<ILogSession>(new CoreException("Access denied"));
        await shell.OpenPathAsync("bad.log");
        Assert.Equal("good.log", shell.Document!.Name);
        Assert.Contains("Access denied", shell.ErrorMessage);
        Assert.False(session.IsDisposed);
        Assert.Single(shell.RecentFiles);
    }

    [Fact]
    public async Task SupersededOpen_DiscardsTheOldSession()
    {
        var first = new TaskCompletionSource<ILogSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stale = new FakeLogSession("stale");
        var current = new FakeLogSession("current");
        var factory = new FakeLogSessionFactory { Open = (_, _) => first.Task };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        var previous = shell.OpenPathAsync("first.log");
        factory.Open = (_, _) => Task.FromResult<ILogSession>(current);
        await shell.OpenPathAsync("second.log");
        first.SetResult(stale);
        await previous;
        Assert.True(stale.IsDisposed);
        Assert.False(current.IsDisposed);
        Assert.Equal("second.log", shell.Document!.Name);
        Assert.False(shell.IsOpening);
    }

    [Fact]
    public void RecentFiles_ArePersistedAndCorruptSettingsAreIgnored()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var file = Path.Combine(folder, "recent.json");
            var store = new RecentFilesStore(file);
            store.Save(["a.log", "A.LOG", "b.log"]);
            Assert.Equal(["a.log", "b.log"], new RecentFilesStore(file).Load());
            File.WriteAllText(file, "bad JSON");
            Assert.Empty(store.Load());
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
