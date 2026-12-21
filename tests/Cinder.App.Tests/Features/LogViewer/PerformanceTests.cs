using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Features.LogViewer;

public class PerformanceTests
{
    private const ulong FileBytes = 10UL * 1024 * 1024 * 1024;
    private const int LineBytes = 128;
    private const int BlockBytes = 8 * 1024 * 1024;
    private const int LinesPerBlock = BlockBytes / LineBytes;
    private const ulong LineCount = FileBytes / LineBytes;

    [Fact(Explicit = true)]
    [Trait("Category", "Performance")]
    public void BenchmarkTenGiBLog()
    {
        var output = Environment.GetEnvironmentVariable("CINDER_BENCHMARK_RESULT")
            ?? throw new InvalidOperationException("Set CINDER_BENCHMARK_RESULT via eng/benchmark-logs.ps1.");
        var path = Path.Combine(Path.GetTempPath(), $"cinder-benchmark-{Guid.NewGuid():N}.log");
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            GenerateLog(path, cancellation);
            var result = Sta.Run(() => Measure(path, cancellation));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { File.Delete(path); }
    }

    private static void GenerateLog(string path, CancellationToken token)
    {
        var block = new byte[BlockBytes];
        for (var line = 0; line < LinesPerBlock; line++)
        {
            var destination = block.AsSpan(line * LineBytes, LineBytes);
            destination.Fill((byte)' ');
            Encoding.ASCII.GetBytes($"row {line:D5} Cinder synthetic benchmark record", destination);
            destination[^1] = (byte)'\n';
        }
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.SequentialScan);
        for (ulong number = 0; number < FileBytes / BlockBytes; number++)
        {
            token.ThrowIfCancellationRequested();
            Encoding.ASCII.GetBytes($"block {number:D5} first", block.AsSpan(0, LineBytes - 1));
            Encoding.ASCII.GetBytes($"block {number:D5} last ", block.AsSpan(BlockBytes - LineBytes, LineBytes - 1));
            stream.Write(block);
        }
        stream.Flush(flushToDisk: true);
        Assert.Equal(FileBytes, (ulong)stream.Length);
    }

    private static BenchmarkResult Measure(string path, CancellationToken token)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        using var errors = new BindingErrors();
        using var motion = MotionSettings.Current.OverrideForTest(false);
        var shell = new ShellViewModel(new LogSessionFactory(), new FakeDialogService(), new FakeRecentFilesStore());
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            ThemeHost.Apply(window.Resources, AppTheme.Forge);
            window.Show();
            window.UpdateLayout();
            dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            var baseline = process.PrivateMemorySize64;
            using var sampleCancellation = new CancellationTokenSource();
            var sampler = SamplePrivateMemoryAsync(baseline, sampleCancellation.Token);
            var clock = new Stopwatch();
            double? previewMs = null, firstViewportMs = null, firstLayoutMs = null, indexStartMs = null;
            shell.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(ShellViewModel.Document) || shell.Document is not { } document) return;
                previewMs = clock.Elapsed.TotalMilliseconds;
                document.PropertyChanged += (_, change) =>
                {
                    if (change.PropertyName == nameof(LogViewerViewModel.IsIndexing) && document.IsIndexing)
                        indexStartMs = clock.Elapsed.TotalMilliseconds;
                    if (change.PropertyName != nameof(LogViewerViewModel.VisibleLines) || document.VisibleLines.Count == 0 || firstViewportMs.HasValue) return;
                    firstViewportMs = clock.Elapsed.TotalMilliseconds;
                    dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                    {
                        window.UpdateLayout();
                        firstLayoutMs = clock.Elapsed.TotalMilliseconds;
                    });
                };
            };
            using var registration = token.Register(() => dispatcher.BeginInvoke(() => shell.Document?.CancelIndexCommand.Execute(null)));
            BenchmarkResult result;
            try
            {
                clock.Start();
                Pump(shell.OpenPathAsync(path));
                token.ThrowIfCancellationRequested();
                var elapsed = clock.Elapsed.TotalMilliseconds;
                var doc = Assert.IsType<LogViewerViewModel>(shell.Document);
                Assert.Null(shell.ErrorMessage);
                Assert.Null(doc.IndexError);
                Assert.True(doc.Progress.IsComplete);
                Assert.Equal(FileBytes, doc.Progress.BytesScanned);
                Assert.Equal(LineCount, doc.Progress.LineCount);
                Assert.NotNull(previewMs);
                Assert.NotNull(firstViewportMs);
                Assert.NotNull(indexStartMs);
                dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                Assert.NotNull(firstLayoutMs);
                VerifyLine(doc, 0);
                var jumpTimes = new List<double>();
                const ulong fourGiBLine = (4UL * 1024 * 1024 * 1024) / LineBytes;
                foreach (var line in new[] { fourGiBLine - 1, fourGiBLine, fourGiBLine + 1, LineCount - 1 })
                {
                    token.ThrowIfCancellationRequested();
                    var jump = Stopwatch.StartNew();
                    Pump(doc.NavigateAsync(line));
                    jumpTimes.Add(jump.Elapsed.TotalMilliseconds);
                    VerifyLine(doc, line);
                }
                Assert.Empty(errors.Messages);
                sampleCancellation.Cancel();
                var peak = sampler.GetAwaiter().GetResult();
                var indexSeconds = (elapsed - indexStartMs.Value) / 1000;
                result = new(FileBytes, LineCount, previewMs.Value, firstViewportMs.Value, firstLayoutMs.Value,
                    indexSeconds, FileBytes / (1024d * 1024) / indexSeconds, baseline, peak, peak - baseline, jumpTimes.Max(), jumpTimes.ToArray());
            }
            finally
            {
                sampleCancellation.Cancel();
                sampler.GetAwaiter().GetResult();
            }
            return result;
        }
        finally { window.Close(); }
    }

    private static void VerifyLine(LogViewerViewModel document, ulong zeroBasedLine)
    {
        var line = Assert.Single(document.VisibleLines, row => row.Number == zeroBasedLine + 1);
        var block = zeroBasedLine / LinesPerBlock;
        var withinBlock = zeroBasedLine % LinesPerBlock;
        var expected = withinBlock switch
        {
            0 => $"block {block:D5} first",
            LinesPerBlock - 1 => $"block {block:D5} last",
            _ => $"row {withinBlock:D5} Cinder synthetic benchmark record",
        };
        Assert.StartsWith(expected, line.Text);
        Assert.Equal((ulong)LineBytes - 1, line.ByteLength);
    }

    private static void Pump(Task task)
    {
        if (!task.IsCompleted)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();
            task.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }
        task.GetAwaiter().GetResult();
    }

    private static Task<long> SamplePrivateMemoryAsync(long baseline, CancellationToken token) => Task.Run(async () =>
    {
        using var process = Process.GetCurrentProcess();
        var peak = baseline;
        while (!token.IsCancellationRequested)
        {
            process.Refresh();
            peak = Math.Max(peak, process.PrivateMemorySize64);
            try { await Task.Delay(50, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
        }
        process.Refresh();
        return Math.Max(peak, process.PrivateMemorySize64);
    });

    private sealed record BenchmarkResult(ulong FileBytes, ulong LineCount, double PreviewMilliseconds, double FirstViewportMilliseconds,
        double FirstLayoutMilliseconds, double IndexSeconds, double MebibytesPerSecond, long BaselinePrivateBytes, long PeakPrivateBytes,
        long PrivateBytesGrowth, double MaxJumpMilliseconds, double[] JumpMilliseconds);
}
