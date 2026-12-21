using System.Windows;
using Cinder.App.Resources;
using Microsoft.Win32;

namespace Cinder.App.Shell;

internal interface IDialogService
{
    string? SelectLogFile();
}

internal sealed class DialogService : IDialogService
{
    public string? SelectLogFile()
    {
        var dialog = new OpenFileDialog { Filter = Strings.Log_FileFilter, CheckFileExists = true };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }
}
