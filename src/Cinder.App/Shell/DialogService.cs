using System.Windows;
using Cinder.App.Features.Preferences;
using Cinder.App.Resources;
using Microsoft.Win32;

namespace Cinder.App.Shell;

internal interface IDialogService
{
    string? SelectLogFile();
    void ShowPreferences();
}

internal sealed class DialogService : IDialogService
{
    public void ShowPreferences()
    {
        var app = (App)Application.Current;
        new PreferencesDialog(new PreferencesViewModel(app.Settings), app.Themes) { Owner = app.MainWindow }.ShowDialog();
    }

    public string? SelectLogFile()
    {
        var dialog = new OpenFileDialog { Filter = Strings.Log_FileFilter, CheckFileExists = true };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }
}
