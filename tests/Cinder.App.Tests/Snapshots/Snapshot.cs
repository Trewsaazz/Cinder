using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Snapshots;

// Renders a whole screen to a PNG so a person or an agent can look at it (docs/snapshots.md).
// Output: artifacts/snapshots/<Theme>/<screen>.png at the repository root.
public static class Snapshot
{
    // 2x, so text and 1 px lines can be judged at the size a high-DPI screen shows them.
    public const double Scale = 2;

    // A document area as a 1440 x 900 window leaves it beside the explorer.
    public static readonly Size Document = new(1280, 800);

    public static string OutputDirectory { get; } = FindOutputDirectory();

    // Forge and Ignition (the default themes) by default. CINDER_SNAPSHOT_THEMES picks others: "all", or names
    // separated by commas ("Forge,Obsidian").
    public static TheoryData<AppTheme> Themes()
    {
        var setting = Environment.GetEnvironmentVariable("CINDER_SNAPSHOT_THEMES");
        var themes = new TheoryData<AppTheme>();
        if (string.IsNullOrWhiteSpace(setting))
        {
            themes.Add(AppTheme.Forge);
            themes.Add(AppTheme.Ignition);
        }
        else if (setting.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var theme in Enum.GetValues<AppTheme>())
                themes.Add(theme);
        }
        else
        {
            foreach (var name in setting.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                themes.Add(Enum.Parse<AppTheme>(name, ignoreCase: true));
        }
        return themes;
    }

    // Hosts the view on a panel-coloured island of the given size (the document area by default)
    // in the theme, lets deferred layout run, and writes the PNG. Returns the file's path.
    public static string Render(FrameworkElement view, AppTheme theme, string screen, Size? size = null, Action<Border>? configure = null)
    {
        var area = size ?? Document;
        var host = new Border { Width = area.Width, Height = area.Height, Child = view };
        host.SetResourceReference(Border.BackgroundProperty, "Brush.Surface.Panel");
        host.SetResourceReference(TextElement.FontFamilyProperty, "Font.UI");
        host.SetResourceReference(TextElement.FontSizeProperty, "FontSize.Body");
        host.SetResourceReference(TextElement.ForegroundProperty, "Brush.Text.Primary");
        Typography.SetNumeralAlignment(host, FontNumeralAlignment.Tabular);
        ThemeHost.Apply(host.Resources, theme);
        configure?.Invoke(host);

        host.Measure(area);
        host.Arrange(new Rect(area));
        host.UpdateLayout();
        // Grids line their headers up with the cells in a deferred dispatcher operation; let it run.
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, () => { });
        host.UpdateLayout();

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(area.Width * Scale), (int)Math.Ceiling(area.Height * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(host);

        var folder = Path.Combine(OutputDirectory, theme.ToString());
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, screen + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(file))
            encoder.Save(stream);
        return file;
    }

    public static string RenderWindow(Window window, AppTheme theme, string screen)
    {
        window.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, () => { });
        window.UpdateLayout();

        var width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        var rect = new Rect(0, 0, width, height);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(window.Background, null, rect);
            dc.DrawRectangle(new VisualBrush(window), null, rect);
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * Scale), (int)Math.Ceiling(height * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var folder = Path.Combine(OutputDirectory, theme.ToString());
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, screen + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(file))
            encoder.Save(stream);
        return file;
    }

    // artifacts/snapshots at the repository root (the folder with Cinder.slnx), so the images
    // are in the same place whichever configuration built the tests. CINDER_SNAPSHOTS_DIR
    // overrides it; with no repository above the binaries they go to snapshots/ beside them.
    private static string FindOutputDirectory()
    {
        var configured = Environment.GetEnvironmentVariable("CINDER_SNAPSHOTS_DIR");
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.GetFullPath(configured);

        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Cinder.slnx")))
                return Path.Combine(folder.FullName, "artifacts", "snapshots");
        }
        return Path.Combine(AppContext.BaseDirectory, "snapshots");
    }
}
