using System.Windows;
using Cinder.App.Interop;
using Cinder.App.Theming;

namespace Cinder.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A stale or wrong cinder_core.dll would fail later in a confusing way; refuse to start instead.
        if (NativeCore.AbiVersion() != NativeCore.ExpectedAbiVersion)
        {
            MessageBox.Show($"cinder_core.dll has C API version {NativeCore.AbiVersion()}; this build needs {NativeCore.ExpectedAbiVersion}. Rebuild the solution.",
                "Cinder", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var theme = new ThemeService(Resources);
        if (ThemeService.Parse(Environment.GetEnvironmentVariable(ThemeService.PreviewVariable)) is { } preview)
            theme.Apply(preview);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (e.Args.Length == 1)
            await window.OpenPathAsync(e.Args[0]);
    }
}
