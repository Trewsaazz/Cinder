using System.IO;
using System.Windows;
using System.Windows.Threading;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Snapshots;

// One test per screen and state. Each renders the real view to artifacts/snapshots/<Theme>/<screen>.png
// (docs/snapshots.md) and fails on binding errors. Add a test here with every new screen.
[Trait("Category", "Snapshots")]
public class ScreenSnapshots
{
    public static TheoryData<AppTheme> Themes() => Snapshot.Themes();

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Empty(AppTheme theme) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);

        var window = new MainWindow { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, theme);
            window.Show();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);

            var file = Snapshot.RenderWindow(window, theme, "main-window");

            Assert.True(File.Exists(file));
            Assert.Empty(errors.Messages);
        }
        finally
        {
            window.Close();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }
    });
}
