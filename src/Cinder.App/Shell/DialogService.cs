using System.Windows;
using Cinder.App.Features.Preferences;
using Cinder.App.Features.Archives;
using Cinder.App.Features.LogViewer;
using Cinder.App.Resources;
using Microsoft.Win32;

namespace Cinder.App.Shell;

internal interface IDialogService
{
    IReadOnlyList<string> SelectLogFiles(bool forMerge = false);
    void ShowPreferences();
    ArchiveMember? SelectArchiveMember(string path, IReadOnlyList<ArchiveMember> members);
}

internal sealed class DialogService : IDialogService
{
    public void ShowPreferences()
    {
        var app = (App)Application.Current;
        new PreferencesDialog(new PreferencesViewModel(app.Settings), app.Themes) { Owner = app.MainWindow }.ShowDialog();
    }

    public ArchiveMember? SelectArchiveMember(string path, IReadOnlyList<ArchiveMember> members)
    {
        var dialog = new ArchiveMemberDialog(path, members) { Owner = Application.Current.MainWindow };
        return dialog.ShowDialog() == true ? dialog.SelectedMember : null;
    }

    public IReadOnlyList<string> SelectLogFiles(bool forMerge = false)
    {
        var dialog = new OpenFileDialog
        {
            Title = forMerge ? Strings.Merge_SelectTwo : Strings.Log_Open,
            Filter = Strings.Log_FileFilter, CheckFileExists = true, Multiselect = true,
        };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileNames : [];
    }
}
