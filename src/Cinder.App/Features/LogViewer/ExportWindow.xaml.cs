using System.ComponentModel;
using System.IO;
using System.Windows;
using Cinder.App.Interop;
using Cinder.App.Resources;
using Microsoft.Win32;

namespace Cinder.App.Features.LogViewer;

public partial class ExportWindow : Window
{
    private readonly LogViewerViewModel _model;
    private CancellationTokenSource? _operation;

    internal ExportWindow(LogViewerViewModel model)
    {
        _model = model;
        InitializeComponent();
        First.Text = (model.VisibleLines.FirstOrDefault()?.Number ?? 1).ToString();
        Last.Text = (model.VisibleLines.LastOrDefault()?.Number ?? model.Progress.LineCount).ToString();
        Filtered.IsEnabled = model.Filter.IsActive;
    }

    private void OnFilteredChanged(object sender, RoutedEventArgs e)
    {
        RangePanel.IsEnabled = Filtered.IsChecked != true;
        Copy.IsEnabled = Filtered.IsChecked != true;
    }

    private bool ReadRange(out ulong first, out ulong last)
    {
        first = 0;
        last = 0;
        if (Filtered.IsChecked == true)
        {
            first = 1;
            last = _model.Filter.Count;
            return true;
        }
        else if (!ulong.TryParse(First.Text, out first) || !ulong.TryParse(Last.Text, out last))
        {
            Status.Text = Strings.Export_InvalidRange;
            return false;
        }
        if (first > 0 && last >= first) return true;
        Status.Text = Strings.Export_InvalidRange;
        return false;
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (!ReadRange(out var first, out var last)) return;
        var dialog = new SaveFileDialog { Filter = "UTF-8 (*.log)|*.log|UTF-8 (*.txt)|*.txt", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        var filtered = Filtered.IsChecked == true;
        await RunAsync(token =>
        {
            (Owner as MainWindow)?.AssertOutputPath(dialog.FileName);
            return _model.ExportAsync(dialog.FileName, first, last, filtered,
                new Progress<double>(value => Progress.Value = value), token);
        });
    }

    private async void OnCopy(object sender, RoutedEventArgs e)
    {
        if (!ReadRange(out var first, out var last)) return;
        await RunAsync(async token => Clipboard.SetText(await _model.ExcerptAsync(first, last, token)));
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_operation is not null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        RangePanel.IsEnabled = Filtered.IsEnabled = Save.IsEnabled = Copy.IsEnabled = false;
        Progress.Value = 0;
        try
        {
            await action(operation.Token);
            Status.Text = Strings.Export_Done;
            Progress.Value = 100;
        }
        catch (OperationCanceledException) { Status.Text = Strings.Export_Cancelled; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CoreException or System.Runtime.InteropServices.ExternalException)
        {
            Status.Text = ex.Message;
        }
        finally
        {
            _operation = null;
            Filtered.IsEnabled = _model.Filter.IsActive;
            Save.IsEnabled = true;
            RangePanel.IsEnabled = Copy.IsEnabled = Filtered.IsChecked != true;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (_operation is { } operation) operation.Cancel();
        else Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_operation is { } operation) { operation.Cancel(); e.Cancel = true; }
        base.OnClosing(e);
    }
}
