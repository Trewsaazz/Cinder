using System.IO;
using System.Windows;
using System.Windows.Threading;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;
using Cinder.App.Shell;
using Cinder.App.Tests.Features.LogViewer;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Search;
using Cinder.App.Features.Annotations;
using Cinder.App.Features.Timeline;
using Cinder.App.Features.Preferences;
using Cinder.App.Features.Archives;
using System.IO.Compression;
using System.Text;
using Cinder.App.Licensing;

namespace Cinder.App.Tests.Snapshots;

// One test per screen and state. Each renders the real view to artifacts/snapshots/<Theme>/<screen>.png
// (docs/snapshots.md) and fails on binding errors. Add a test here with every new screen.
[Trait("Category", "Snapshots")]
public class ScreenSnapshots
{
    public static TheoryData<AppTheme> Themes() => Snapshot.Themes();

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Empty(AppTheme theme) => RenderMainWindow(theme, "main-window");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_OpenLog(AppTheme theme) => RenderMainWindow(theme, "main-window-open-log");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Indexing(AppTheme theme) => RenderMainWindow(theme, "main-window-indexing");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_LongLine(AppTheme theme) => RenderMainWindow(theme, "main-window-long-line");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Search(AppTheme theme) => RenderMainWindow(theme, "main-window-search");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Filter(AppTheme theme) => RenderMainWindow(theme, "main-window-filter");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Annotations(AppTheme theme) => RenderMainWindow(theme, "main-window-annotations");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Timeline(AppTheme theme) => RenderMainWindow(theme, "main-window-timeline");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Follow(AppTheme theme) => RenderMainWindow(theme, "main-window-follow");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Split(AppTheme theme) => RenderMainWindow(theme, "main-window-split");

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_SplitTools(AppTheme theme) => RenderMainWindow(theme, "main-window-split-tools");

    [Theory]
    [MemberData(nameof(Themes))]
    public void Preferences_Appearance(AppTheme theme) => RenderPreferences(theme, false);

    [Theory]
    [MemberData(nameof(Themes))]
    public void Preferences_Spanish(AppTheme theme)
    {
        var previous = Cinder.App.Resources.Strings.Culture;
        try
        {
            Cinder.App.Resources.Strings.Culture = System.Globalization.CultureInfo.GetCultureInfo("es");
            RenderPreferences(theme, false, "appearance-es");
        }
        finally { Cinder.App.Resources.Strings.Culture = previous; }
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_JsonColumns(AppTheme theme) => RenderMainWindow(theme, "main-window-json");

    [Theory]
    [MemberData(nameof(Themes))]
    public void License_Gate(AppTheme theme) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var window = new LicenseWindow(new UnverifiedLicenseService(""), true) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(window.Resources, theme);
        try { window.Show(); Snapshot.RenderWindow(window, theme, "license-gate"); Assert.Empty(errors.Messages); }
        finally { window.Close(); }
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Export_Range(AppTheme theme) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        using var model = new LogViewerViewModel("sample.log", new FakeLogSession("first\nsecond\nthird"), "");
        model.IndexAsync().GetAwaiter().GetResult();
        var window = new ExportWindow(model) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(window.Resources, theme);
        try { window.Show(); Snapshot.RenderWindow(window, theme, "export-range"); Assert.Empty(errors.Messages); }
        finally { window.Close(); }
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Preferences_ThemeEditor(AppTheme theme) => RenderPreferences(theme, true);

    [Theory]
    [MemberData(nameof(Themes))]
    public void Archive_MemberPicker(AppTheme theme) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var dialog = new ArchiveMemberDialog(@"C:\Logs\bundle.zip",
            [new(0, 1, "gateway.log", 142800), new(1, 1, "worker.log", 75300), new(2, 1, "archive/service.log", 41600)])
        { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(dialog.Resources, theme);
        try
        {
            dialog.Show();
            Snapshot.RenderWindow(dialog, theme, "archive-member-picker");
            Assert.Empty(errors.Messages);
        }
        finally { dialog.Close(); }
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Archive(AppTheme theme) => RenderStaticLog(theme, false);

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_Merged(AppTheme theme) => RenderStaticLog(theme, true);

    private static void RenderStaticLog(AppTheme theme, bool merge) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var directory = Directory.CreateTempSubdirectory("cinder-snapshot-");
        try
        {
            var gateway = Path.Combine(directory.FullName, "gateway.gz");
            using (var gzip = new GZipStream(File.Create(gateway), CompressionLevel.Fastest))
                gzip.Write(Encoding.UTF8.GetBytes(string.Join('\n', Enumerable.Range(1, 60).Select(i =>
                    $"2026-12-21 12:30:{i % 60:00}.000 INFO Request {i:0000} completed successfully"))));
            var worker = Path.Combine(directory.FullName, "worker.log");
            File.WriteAllText(worker, string.Join('\n', Enumerable.Range(1, 60).Select(i =>
                $"2026-12-21 12:30:{i % 60:00}.500 WARN Worker {i:0000} retry scheduled")));
            var shell = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
            if (merge) shell.MergePathsAsync([gateway, worker]).GetAwaiter().GetResult();
            else shell.OpenPathAsync(gateway).GetAwaiter().GetResult();
            Assert.NotNull(shell.Document);
            var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
            ThemeHost.Apply(window.Resources, theme);
            try
            {
                window.Show();
                Snapshot.RenderWindow(window, theme, merge ? "main-window-merged" : "main-window-archive");
                Assert.Empty(errors.Messages);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    });

    private static void RenderPreferences(AppTheme theme, bool editor, string? screen = null) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var directory = Directory.CreateTempSubdirectory("cinder-appearance-");
        try
        {
            var store = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
            Assert.True(store.TrySave(new AppSettings(theme)));
            var themes = new ThemeService(new ResourceDictionary());
            themes.Apply(theme);
            Window window = editor ? new CustomThemeDialog(new CustomThemeViewModel(store), themes)
                : new PreferencesDialog(new PreferencesViewModel(store), themes);
            window.ShowActivated = false;
            window.Left = window.Top = -10000;
            ThemeHost.Apply(window.Resources, theme);
            try
            {
                window.Show();
                Snapshot.RenderWindow(window, theme, screen ?? (editor ? "theme-editor" : "appearance"));
                Assert.Empty(errors.Messages);
            }
            finally { window.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    });

    private static void RenderMainWindow(AppTheme theme, string screen) => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);

        var text = string.Join('\n', Enumerable.Range(1, 200).Select(i =>
            $"2026-12-21 12:30:{i % 60:00}.000 INFO  Request {i:0000} completed successfully"));
        if (screen == "main-window-json")
            text = string.Join('\n', Enumerable.Range(1, 80).Select(i => System.Text.Json.JsonSerializer.Serialize(new
            { time = $"12:30:{i % 60:00}", level = i % 4 == 0 ? "WARN" : "INFO", message = $"Request {i:0000}", durationMs = i * 7 })));
        if (screen == "main-window-long-line")
            text = "2026-12-21 12:30:00.000 INFO  Long payload " + string.Concat(Enumerable.Repeat("sample-data-", 2500)) + " END\n" + text;
        if (screen == "main-window-search")
            text = "2026-12-21 12:30:00.000 ERROR Request failed: ERROR timeout\n" + text + "\n2026-12-21 12:31:00.000 ERROR Retry failed";
        if (screen is "main-window-filter" or "main-window-annotations")
            text = "2026-12-21 12:30:00.000 WARN Request timeout\n2026-12-21 12:30:01.000 ERROR Retry failed\n" + text;
        TimestampRecord[]? timelineRecords = null;
        if (screen == "main-window-timeline")
        {
            var start = new DateTimeOffset(2026, 12, 21, 12, 30, 0, TimeSpan.Zero);
            int[] counts = [12, 47, 21, 8, 63, 49];
            var times = counts.SelectMany((count, minute) => Enumerable.Range(0, count).Select(second => start.AddMinutes(minute).AddSeconds(second % 60))).ToArray();
            text = string.Join('\n', times.Select((time, index) => $"{time:yyyy-MM-dd HH:mm:ss.fff} INFO  Request {index + 1:0000} completed successfully"));
            timelineRecords = times.Select((time, index) => new TimestampRecord((ulong)index + 1, time.ToUnixTimeMilliseconds() * 1000)).ToArray();
        }
        var session = new FakeLogSession(text);
        if (timelineRecords is not null)
            session.OpenTimestamp = _ => Task.FromResult<ITimestampSession>(new FakeTimestampSession([new(session.Length, true, timelineRecords)]));
        if (screen == "main-window-filter")
            session.OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(new FakeSearchSession([new(0, 1, 0, 0, ""), new(1, 2, 0, 0, "")]));
        if (screen == "main-window-search")
        {
            var matches = new SearchMatch[] { new(0, 1, 24, 5, "ERROR"), new(1, 1, 46, 5, "ERROR"), new(2, 202, 24, 5, "ERROR") };
            session.OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(new FakeSearchSession(matches));
        }
        if (screen == "main-window-indexing")
        {
            var calls = 0;
            session.NextIndex = token => ++calls == 1
                ? Task.FromResult(new IndexProgress(session.Length / 2, 100, false))
                : WaitForCancellation(token);
        }
        var factory = new FakeLogSessionFactory
        {
            Open = (path, _) => Task.FromResult<ILogSession>(path.EndsWith("worker.log", StringComparison.OrdinalIgnoreCase)
                ? new FakeLogSession(string.Join('\n', Enumerable.Range(1, 160).Select(i =>
                    $"2026-12-21 12:31:{i % 60:00}.000 WARN Worker {i:0000} retry scheduled")))
                : session)
        };
        var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        var opening = screen == "main-window" ? Task.CompletedTask : shell.OpenPathAsync(@"C:\Logs\application.log");
        if (screen != "main-window-indexing")
            opening.GetAwaiter().GetResult();
        if (screen == "main-window-json") shell.Document!.IsStructured = true;
        if (screen is "main-window-split" or "main-window-split-tools")
        {
            shell.OpenPathAsync(@"C:\Logs\worker.log").GetAwaiter().GetResult();
            shell.SelectDocument(shell.Documents[0]);
            shell.ToggleSplitCommand.Execute(null);
            if (screen == "main-window-split-tools")
            {
                shell.Document!.Annotations.ShowCommand.Execute(null);
                shell.RightDocument!.Search.Show();
            }
        }
        if (screen == "main-window-search")
        {
            shell.Document!.Search.Show();
            shell.Document.Search.Query = "ERROR";
            shell.Document.Search.FindCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        }
        if (screen == "main-window-filter")
        {
            shell.Document!.Filter.ShowCommand.Execute(null);
            shell.Document.Filter.Query = "WARN|ERROR";
            shell.Document.Filter.UseRegex = true;
            shell.Document.Filter.ApplyCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        }
        if (screen == "main-window-annotations")
        {
            var marks = shell.Document!.Annotations;
            marks.ShowCommand.Execute(null);
            marks.Pattern = "timeout";
            marks.Colour = HighlightColour.Warning;
            marks.AddRuleCommand.Execute(null);
            marks.SelectLine(1);
            marks.ToggleBookmarkCommand.Execute(null);
            marks.Note = "Investigate timeout";
            marks.SaveNoteCommand.Execute(null);
        }
        if (screen == "main-window-timeline")
        {
            shell.Document!.Timeline.ShowCommand.Execute(null);
            shell.Document.Timeline.TargetTime = "2026-12-21 12:31:00";
            shell.Document.Timeline.ScanCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        }
        if (screen == "main-window-follow") shell.Document!.ToggleFollowCommand.Execute(null);
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, theme);
            window.Show();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Render);

            var file = Snapshot.RenderWindow(window, theme, screen);

            Assert.True(File.Exists(file));
            Assert.Empty(errors.Messages);
        }
        finally
        {
            window.Close();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }
    });

    private static async Task<IndexProgress> WaitForCancellation(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException();
    }
}
