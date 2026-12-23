using System.Windows.Controls;
using System.Windows;
using System.IO;
using Microsoft.Win32;
using Cinder.App.Shell;
using Cinder.App.Resources;
namespace Cinder.App.Features.Filters;
public partial class FilterView : UserControl
{
    public FilterView() => InitializeComponent();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (DataContext is not FilterViewModel model) return;
        if (!model.CurrentDefinition.IsValid) { MessageBox.Show(Window.GetWindow(this), Strings.Search_EnterQuery); return; }
        var picker = new SaveFileDialog { Filter = "Cinder (*.cinder-filter)|*.cinder-filter", AddExtension = true };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            (Window.GetWindow(this) as MainWindow)?.AssertOutputPath(picker.FileName);
            SessionFile.Save(picker.FileName, model.CurrentDefinition);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(Window.GetWindow(this), ex.Message); }
    }

    private async void OnLoad(object sender, RoutedEventArgs e)
    {
        if (DataContext is not FilterViewModel model) return;
        var picker = new OpenFileDialog { Filter = "Cinder (*.cinder-filter)|*.cinder-filter" };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var filter = SessionFile.Load<SavedFilter>(picker.FileName);
            if (!filter.IsValid) throw new IOException(Strings.Session_Invalid);
            await model.RestoreAsync(filter, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(Window.GetWindow(this), ex.Message); }
    }
}
