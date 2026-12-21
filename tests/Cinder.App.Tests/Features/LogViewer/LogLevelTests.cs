using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;

namespace Cinder.App.Tests.Features.LogViewer;

public class LogLevelTests
{
    [Theory]
    [InlineData("2026-03-01 [WARN] sample", "Warning")]
    [InlineData("DEBUG: data", "Debug")]
    [InlineData("trace event", "Trace")]
    [InlineData("error_code warningly", "Unknown")]
    [InlineData("2025-01-01 critical failure", "Fatal")]
    [InlineData("[info] message", "Info")]
    [InlineData("[ERROR] error", "Error")]
    public void DetectsDelimitedLevels(string line, string expected) => Assert.Equal(expected, LogLevelDetector.Detect(line).ToString());

    [Fact]
    public async Task OriginalLevelSurvivesEncodedLongLineSlices()
    {
        var path = Path.GetTempFileName();
        var token = TestContext.Current.CancellationToken;
        try
        {
            await File.WriteAllTextAsync(path, "[WARN] " + new string('x', 10000) + " ERROR", Encoding.Unicode, token);
            using var file = await new LogSessionFactory().OpenAsync(path, token);
            while (!(await file.IndexNextAsync(token)).IsComplete) { }
            var first = Assert.Single(await file.ReadLinesAsync(0, 1, token));
            var tail = Assert.Single(await file.ReadLinesAsync(0, 1, token, 20000));
            Assert.Equal("WARN", first.LevelLabel);
            Assert.Equal(first.Level, tail.Level);
        }
        finally { File.Delete(path); }
    }
}
