using System.Text;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

internal interface ILogSession : IDisposable
{
    ulong Length { get; }
    /// <exception cref="CoreException">The file could not be read.</exception>
    Task<string> ReadPreviewAsync(CancellationToken cancellationToken);
    /// <exception cref="CoreException">The file changed or indexing failed.</exception>
    Task<IndexProgress> IndexNextAsync(CancellationToken cancellationToken);
    /// <exception cref="CoreException">The requested line is unavailable or reading failed.</exception>
    Task<IReadOnlyList<LogLine>> ReadLinesAsync(ulong start, int count, CancellationToken cancellationToken);
}

internal readonly record struct IndexProgress(ulong BytesScanned, ulong LineCount, bool IsComplete);

internal sealed record LogLine(ulong Number, string Text, bool IsTruncated)
{
    public string DisplayText => IsTruncated ? Text + Strings.Log_TruncatedLine : Text;
}

internal interface ILogSessionFactory
{
    /// <exception cref="CoreException">The file could not be opened.</exception>
    Task<ILogSession> OpenAsync(string path, CancellationToken cancellationToken);
}

internal sealed class LogSessionFactory : ILogSessionFactory
{
    public Task<ILogSession> OpenAsync(string path, CancellationToken cancellationToken) => Task.Run<ILogSession>(() =>
    {
        var (handle, length) = NativeCore.Open(path);
        if (cancellationToken.IsCancellationRequested)
        {
            handle.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return new LogSession(handle, length);
    }, cancellationToken);
}

internal sealed class LogSession(SessionHandle handle, ulong length) : ILogSession
{
    internal const int PreviewBytes = 64 * 1024;
    public ulong Length => length;

    public Task<string> ReadPreviewAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var buffer = new byte[(int)Math.Min(length, PreviewBytes)];
        var count = NativeCore.Read(handle, 0, buffer);
        cancellationToken.ThrowIfCancellationRequested();
        return Encoding.UTF8.GetString(buffer, 0, count).TrimStart('\uFEFF');
    }, cancellationToken);

    public Task<IndexProgress> IndexNextAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (bytes, lines, complete) = NativeCore.IndexNext(handle);
        return new IndexProgress(bytes, lines, complete);
    }, cancellationToken);

    public Task<IReadOnlyList<LogLine>> ReadLinesAsync(ulong start, int count, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<LogLine>>(() =>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 512);
        var lines = new List<LogLine>(count);
        var buffer = new byte[8192];
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = checked(start + (ulong)index);
            var (written, truncated) = NativeCore.ReadLine(handle, line, buffer);
            var text = Encoding.UTF8.GetString(buffer, 0, written);
            if (line == 0) text = text.TrimStart('\uFEFF');
            lines.Add(new(checked(line + 1), text, truncated));
        }
        return lines;
    }, cancellationToken);

    public void Dispose() => handle.Dispose();
}
