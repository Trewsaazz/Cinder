using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Shell;

namespace Cinder.App.Tests.Features.LogViewer;

public class EncodingTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public async Task DetectAndDecodePreviewAndLines(int encodingCode, bool bom)
    {
        var expected = (LogEncoding)encodingCode;
        var encoding = expected switch
        {
            LogEncoding.Utf8 => new UTF8Encoding(true),
            LogEncoding.Utf16Le => Encoding.Unicode,
            LogEncoding.Utf16Be => Encoding.BigEndianUnicode,
            _ => CodePagesEncodingProvider.Instance.GetEncoding(1252)!,
        };
        const string text = "café\r\n\nnext\nlast";
        var path = Path.GetTempFileName();
        try
        {
            var bytes = (bom ? encoding.GetPreamble() : []).Concat(encoding.GetBytes(text)).ToArray();
            await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
            using var session = await new LogSessionFactory().OpenAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(expected, session.Format.Encoding);
            Assert.Equal(DetectedLineEndings.Mixed, session.Format.DetectedEndings);
            Assert.Equal(text, await session.ReadPreviewAsync(TestContext.Current.CancellationToken));
            var progress = await session.IndexNextAsync(TestContext.Current.CancellationToken);
            Assert.True(progress.IsComplete);
            Assert.Equal(4UL, progress.LineCount);
            var rows = await session.ReadLinesAsync(0, 4, TestContext.Current.CancellationToken);
            Assert.Equal(["café", "", "next", "last"], rows.Select(row => row.Text));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ExplicitLineModesAndEncodingOverrideAreApplied()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("café\r\nnext\nlast"), TestContext.Current.CancellationToken);
            var factory = new LogSessionFactory();
            using var lf = await factory.OpenAsync(path, TestContext.Current.CancellationToken, new(LogEncoding.Windows1252, LogLineMode.Lf));
            Assert.Equal(LogEncoding.Windows1252, lf.Format.Encoding);
            Assert.Equal(3UL, (await lf.IndexNextAsync(TestContext.Current.CancellationToken)).LineCount);
            Assert.Equal("cafÃ©\u240D", (await lf.ReadLinesAsync(0, 1, TestContext.Current.CancellationToken))[0].Text);
            using var crlf = await factory.OpenAsync(path, TestContext.Current.CancellationToken, new(LogEncoding.Utf8, LogLineMode.Crlf));
            Assert.Equal(2UL, (await crlf.IndexNextAsync(TestContext.Current.CancellationToken)).LineCount);
            Assert.Equal("next\u240Alast", (await crlf.ReadLinesAsync(1, 1, TestContext.Current.CancellationToken))[0].Text);
            Assert.Equal("café\nnext\u240Alast", LogFormat.DisplayPreview(await crlf.ReadPreviewAsync(TestContext.Current.CancellationToken), LogLineMode.Crlf));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ApplyFormatReopensSamePathAndPreservesCurrentDocumentOnFailure()
    {
        var original = new FakeLogSession();
        var options = new LogFormatOptions(LogEncoding.Utf16Be, LogLineMode.Crlf);
        var replacement = new FakeLogSession("replacement") { Options = options, Format = new(LogEncoding.Utf16Be, DetectedLineEndings.Crlf, 0) };
        var factory = new FakeLogSessionFactory { Open = (_, _) => Task.FromResult<ILogSession>(original) };
        using var shell = new ShellViewModel(factory, new FakeDialogService(), new FakeRecentFilesStore());
        await shell.OpenPathAsync("format.log");
        var path = shell.Document!.Path;
        factory.OpenFormatted = (openedPath, _, selected) =>
        {
            Assert.Equal(path, openedPath);
            Assert.Equal(options, selected);
            return Task.FromResult<ILogSession>(replacement);
        };
        shell.Document.EncodingChoice = options.Encoding;
        shell.Document.LineModeChoice = options.LineMode;
        await shell.Document.ApplyFormatCommand.ExecuteAsync(null);
        Assert.True(original.IsDisposed);
        Assert.Equal("replacement", shell.Document.VisibleLines[0].Text);
        Assert.Equal(options.Encoding, shell.Document.EncodingChoice);
        factory.OpenFormatted = (_, _, _) => Task.FromException<ILogSession>(new CoreException("Cannot reopen"));
        shell.Document.EncodingChoice = LogEncoding.Utf8;
        await shell.Document.ApplyFormatCommand.ExecuteAsync(null);
        Assert.False(replacement.IsDisposed);
        Assert.Contains("Cannot reopen", shell.ErrorMessage);
        Assert.Equal("replacement", shell.Document.VisibleLines[0].Text);
    }
}
