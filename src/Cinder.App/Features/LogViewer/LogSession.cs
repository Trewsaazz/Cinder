using Cinder.App.Interop;
using Cinder.App.Resources;
using Cinder.App.Features.Search;
using Cinder.App.Features.Timeline;

namespace Cinder.App.Features.LogViewer;

internal interface ILogSession : IDisposable
{
    ulong Length { get; }
    LogFormatOptions Options { get; }
    LogFormatInfo Format { get; }
    void RetainBackingFile(LogSource source);
    Task<FileChange> RefreshAsync(CancellationToken cancellationToken);
    Task<ITimestampSession> CreateTimestampAsync(CancellationToken cancellationToken);
    Task<int> ReadBytesAsync(ulong offset, byte[] buffer, int count, CancellationToken cancellationToken);
    Task<ISearchSession> CreateSearchAsync(string query, SearchOptions options, CancellationToken cancellationToken);
    /// <exception cref="CoreException">The file could not be read.</exception>
    Task<string> ReadPreviewAsync(CancellationToken cancellationToken);
    /// <exception cref="CoreException">The file changed or indexing failed.</exception>
    Task<IndexProgress> IndexNextAsync(CancellationToken cancellationToken);
    /// <exception cref="CoreException">The requested line is unavailable or reading failed.</exception>
    Task<IReadOnlyList<LogLine>> ReadLinesAsync(ulong start, int count, CancellationToken cancellationToken, ulong byteOffset = 0);
}

internal enum FileChange : uint { Unchanged, Appended, Replaced, Waiting }

internal readonly record struct IndexProgress(ulong BytesScanned, ulong LineCount, bool IsComplete, DetectedLineEndings DetectedEndings = DetectedLineEndings.None);

internal sealed record LogLine(ulong Number, string Text, bool IsTruncated, ulong ByteLength = 0, ulong SliceOffset = 0,
    byte[]? SourceBytes = null, LogEncoding SourceEncoding = LogEncoding.Utf8, LogLevel Level = LogLevel.Unknown)
{
    public string LevelLabel => LogLevelDetector.Label(Level);
    public string DisplayText => (SliceOffset > 0 && Text.Length > 0 ? Strings.Log_PreviousText : string.Empty)
        + Text + (IsTruncated ? Strings.Log_TruncatedLine : string.Empty);
}

internal interface ILogSessionFactory
{
    /// <exception cref="CoreException">The file could not be opened.</exception>
    Task<ILogSession> OpenAsync(string path, CancellationToken cancellationToken, LogFormatOptions options = default);
}

internal sealed class LogSessionFactory : ILogSessionFactory
{
    public Task<ILogSession> OpenAsync(string path, CancellationToken cancellationToken, LogFormatOptions options = default) => Task.Run<ILogSession>(() =>
    {
        var (handle, length, format) = NativeCore.Open(path, (uint)options.Encoding, (uint)options.LineMode);
        if (cancellationToken.IsCancellationRequested)
        {
            handle.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return new LogSession(handle, length, options,
            new((LogEncoding)format.Encoding, (DetectedLineEndings)format.DetectedEndings, checked((int)format.BomBytes)));
    }, cancellationToken);
}

internal sealed class LogSession(SessionHandle handle, ulong length, LogFormatOptions options, LogFormatInfo format) : ILogSession
{
    internal const int PreviewBytes = 64 * 1024;
    internal const int LineSliceBytes = 8 * 1024;
    private ulong _length = length;
    public ulong Length => Volatile.Read(ref _length);
    public LogFormatOptions Options => options;
    public LogFormatInfo Format => format;
    public void RetainBackingFile(LogSource source)
    {
        if (source.IsSnapshot) handle.OwnBackingLifetime(source.Retain());
    }

    public Task<FileChange> RefreshAsync(CancellationToken token) => Task.Run(() =>
    {
        var (change, updatedLength) = NativeCore.Refresh(handle);
        Volatile.Write(ref _length, updatedLength);
        return (FileChange)change;
    }, token);

    public Task<int> ReadBytesAsync(ulong offset, byte[] buffer, int count, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var read = NativeCore.Read(handle, offset, buffer, count);
        token.ThrowIfCancellationRequested();
        return read;
    }, token);

    public Task<ITimestampSession> CreateTimestampAsync(CancellationToken token) => Task.Run<ITimestampSession>(() =>
    {
        var cursor = NativeCore.NewTimestamp(handle);
        if (token.IsCancellationRequested) { cursor.Dispose(); token.ThrowIfCancellationRequested(); }
        return new TimestampSession(handle, cursor);
    }, token);

    public Task<ISearchSession> CreateSearchAsync(string query, SearchOptions searchOptions, CancellationToken cancellationToken) => Task.Run<ISearchSession>(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var search = NativeCore.NewSearch(handle, query, (uint)searchOptions);
        if (cancellationToken.IsCancellationRequested)
        {
            search.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return new SearchSession(handle, search, format.Encoding);
    }, cancellationToken);

    public Task<string> ReadPreviewAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = Length - (ulong)format.BomBytes;
        var buffer = new byte[(int)Math.Min(remaining, PreviewBytes)];
        var count = NativeCore.Read(handle, (ulong)format.BomBytes, buffer);
        cancellationToken.ThrowIfCancellationRequested();
        return LogFormat.Decode(format.Encoding, buffer.AsSpan(0, count), (ulong)count == remaining);
    }, cancellationToken);

    public Task<IndexProgress> IndexNextAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (bytes, lines, complete, endings) = NativeCore.IndexNext(handle);
        return new IndexProgress(bytes, lines, complete, (DetectedLineEndings)endings);
    }, cancellationToken);

    public Task<IReadOnlyList<LogLine>> ReadLinesAsync(ulong start, int count, CancellationToken cancellationToken, ulong byteOffset = 0) => Task.Run<IReadOnlyList<LogLine>>(() =>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 512);
        var lines = new List<LogLine>(count);
        var buffer = new byte[LineSliceBytes];
        var prefixBuffer = byteOffset == 0 ? null : new byte[(LogLevelDetector.PrefixCharacters + 1) * 4];
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = checked(start + (ulong)index);
            var slice = NativeCore.ReadLine(handle, line, byteOffset, buffer);
            var truncated = slice.Offset + (ulong)slice.Written < slice.Length;
            var text = LogFormat.Decode(format.Encoding, buffer.AsSpan(0, checked((int)slice.Written)), !truncated);
            var prefix = text;
            if (slice.Offset != 0 && prefixBuffer is not null)
            {
                var beginning = NativeCore.ReadLine(handle, line, 0, prefixBuffer);
                prefix = LogFormat.Decode(format.Encoding, prefixBuffer.AsSpan(0, checked((int)beginning.Written)), (ulong)beginning.Written == beginning.Length);
            }
            lines.Add(new(checked(line + 1), LogFormat.DisplayLine(text), truncated, slice.Length, slice.Offset,
                buffer.AsSpan(0, checked((int)slice.Written)).ToArray(), format.Encoding, LogLevelDetector.Detect(prefix)));
        }
        return lines;
    }, cancellationToken);

    public void Dispose() => handle.Dispose();
}
