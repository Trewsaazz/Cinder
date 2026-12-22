using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;
using Cinder.App.Features.Search;
using Cinder.App.Features.Timeline;

namespace Cinder.App.Tests.Features.LogViewer;

internal sealed class FakeLogSession(string text = "first\nsecond\n") : ILogSession
{
    private LogSource? _backingSource;
    public bool IsDisposed { get; private set; }
    public ulong Length => (ulong)System.Text.Encoding.UTF8.GetByteCount(text);
    public LogFormatOptions Options { get; init; }
    public LogFormatInfo Format { get; init; } = new(LogEncoding.Utf8, DetectedLineEndings.Lf, 0);
    public Func<CancellationToken, Task<FileChange>>? Refresh { get; set; }
    public Task<FileChange> RefreshAsync(CancellationToken token) => Refresh?.Invoke(token) ?? Task.FromResult(FileChange.Unchanged);
    public Func<CancellationToken, Task<ITimestampSession>>? OpenTimestamp { get; set; }
    public Task<ITimestampSession> CreateTimestampAsync(CancellationToken token) =>
        OpenTimestamp?.Invoke(token) ?? throw new InvalidOperationException("No fake timestamp cursor configured");
    public Func<string, SearchOptions, CancellationToken, Task<ISearchSession>>? OpenSearch { get; set; }
    public Task<ISearchSession> CreateSearchAsync(string query, SearchOptions options, CancellationToken cancellationToken) =>
        OpenSearch?.Invoke(query, options, cancellationToken) ?? throw new InvalidOperationException("No fake search configured");
    public Task<int> ReadBytesAsync(ulong offset, byte[] buffer, int count, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        var start = (int)Math.Min(offset, (ulong)bytes.Length);
        var read = Math.Min(bytes.Length - start, count);
        bytes.AsSpan(start, read).CopyTo(buffer);
        return Task.FromResult(read);
    }
    public Task<string> ReadPreviewAsync(CancellationToken cancellationToken) => Task.FromResult(text);
    private string[] Lines => text.Length == 0 ? [] : (text.EndsWith('\n') ? text[..^1] : text).Split('\n');
    public Func<CancellationToken, Task<IndexProgress>>? NextIndex { get; set; }
    public Func<ulong, int, CancellationToken, Task<IReadOnlyList<LogLine>>>? ReadPage { get; set; }
    public Func<ulong, int, ulong, CancellationToken, Task<IReadOnlyList<LogLine>>>? ReadSlice { get; set; }
    public Task<IndexProgress> IndexNextAsync(CancellationToken cancellationToken) =>
        NextIndex?.Invoke(cancellationToken) ?? Task.FromResult(new IndexProgress(Length, (ulong)Lines.Length, true));
    public Task<IReadOnlyList<LogLine>> ReadLinesAsync(ulong start, int count, CancellationToken cancellationToken, ulong byteOffset = 0) =>
        ReadSlice?.Invoke(start, count, byteOffset, cancellationToken) ?? ReadPage?.Invoke(start, count, cancellationToken) ??
        Task.FromResult<IReadOnlyList<LogLine>>(Lines.Skip((int)start).Take(count).Select((line, index) =>
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(line.TrimEnd('\r'));
            var offset = (int)Math.Min(byteOffset, (ulong)bytes.Length);
            var length = Math.Min(bytes.Length - offset, LogSession.LineSliceBytes);
            return new LogLine(start + (ulong)index + 1, System.Text.Encoding.UTF8.GetString(bytes, offset, length),
                offset + length < bytes.Length, (ulong)bytes.Length, (ulong)offset, Level: LogLevelDetector.Detect(line));
        }).ToArray());
    public void RetainBackingFile(LogSource source)
    {
        if (source.IsSnapshot) _backingSource = source.Retain();
    }
    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        _backingSource?.Dispose();
    }
}

internal sealed class FakeLogSessionFactory : ILogSessionFactory
{
    public Func<string, CancellationToken, Task<ILogSession>> Open { get; set; } = (_, _) => Task.FromResult<ILogSession>(new FakeLogSession());
    public Func<string, CancellationToken, LogFormatOptions, Task<ILogSession>>? OpenFormatted { get; set; }
    public Task<ILogSession> OpenAsync(string path, CancellationToken cancellationToken, LogFormatOptions options = default) =>
        OpenFormatted?.Invoke(path, cancellationToken, options) ?? Open(path, cancellationToken);
}

internal sealed class FakeDialogService : IDialogService
{
    public bool PreferencesShown { get; private set; }
    public void ShowPreferences() => PreferencesShown = true;
    public string? Selected { get; set; }
    public IReadOnlyList<string>? SelectedFiles { get; set; }
    public Func<string, IReadOnlyList<ArchiveMember>, ArchiveMember?>? SelectMember { get; set; }
    public ArchiveMember? SelectArchiveMember(string path, IReadOnlyList<ArchiveMember> members) =>
        SelectMember is { } select ? select(path, members) : members.FirstOrDefault();
    public IReadOnlyList<string> SelectLogFiles(bool forMerge = false) => SelectedFiles ?? (Selected is { } path ? [path] : []);
}

internal sealed class FakeRecentFilesStore : IRecentFilesStore
{
    private string[] _paths = [];
    public IReadOnlyList<string> Load() => _paths;
    public void Save(IReadOnlyList<string> paths) => _paths = paths.ToArray();
}
