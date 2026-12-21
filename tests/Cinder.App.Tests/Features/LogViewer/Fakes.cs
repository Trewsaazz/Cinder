using Cinder.App.Features.LogViewer;
using Cinder.App.Shell;

namespace Cinder.App.Tests.Features.LogViewer;

internal sealed class FakeLogSession(string text = "first\nsecond\n") : ILogSession
{
    public bool IsDisposed { get; private set; }
    public ulong Length => (ulong)System.Text.Encoding.UTF8.GetByteCount(text);
    public Task<string> ReadPreviewAsync(CancellationToken cancellationToken) => Task.FromResult(text);
    private string[] Lines => text.Length == 0 ? [] : (text.EndsWith('\n') ? text[..^1] : text).Split('\n');
    public Func<CancellationToken, Task<IndexProgress>>? NextIndex { get; set; }
    public Func<ulong, int, CancellationToken, Task<IReadOnlyList<LogLine>>>? ReadPage { get; set; }
    public Task<IndexProgress> IndexNextAsync(CancellationToken cancellationToken) =>
        NextIndex?.Invoke(cancellationToken) ?? Task.FromResult(new IndexProgress(Length, (ulong)Lines.Length, true));
    public Task<IReadOnlyList<LogLine>> ReadLinesAsync(ulong start, int count, CancellationToken cancellationToken) =>
        ReadPage?.Invoke(start, count, cancellationToken) ??
        Task.FromResult<IReadOnlyList<LogLine>>(Lines.Skip((int)start).Take(count).Select((line, index) => new LogLine(start + (ulong)index + 1, line.TrimEnd('\r'), false)).ToArray());
    public void Dispose() => IsDisposed = true;
}

internal sealed class FakeLogSessionFactory : ILogSessionFactory
{
    public Func<string, CancellationToken, Task<ILogSession>> Open { get; set; } = (_, _) => Task.FromResult<ILogSession>(new FakeLogSession());
    public Task<ILogSession> OpenAsync(string path, CancellationToken cancellationToken) => Open(path, cancellationToken);
}

internal sealed class FakeDialogService : IDialogService
{
    public string? Selected { get; set; }
    public string? SelectLogFile() => Selected;
}

internal sealed class FakeRecentFilesStore : IRecentFilesStore
{
    private string[] _paths = [];
    public IReadOnlyList<string> Load() => _paths;
    public void Save(IReadOnlyList<string> paths) => _paths = paths.ToArray();
}
