using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Features.Search;

[Flags]
internal enum SearchOptions : uint { None = 0, MatchCase = 1, WholeWord = 2, Regex = 4, IncludeLines = 8, ExcludeLines = 16 }
internal readonly record struct SearchProgress(ulong BytesScanned, ulong MatchCount, bool IsComplete);
internal sealed record SearchMatch(ulong Index, ulong LineNumber, ulong ByteOffset, ulong ByteLength, string Excerpt)
{
    public string Location => string.Format(Strings.Search_ResultLocation, LineNumber, ByteOffset);
}
internal readonly record struct MatchRange(ulong Index, ulong Offset, ulong Length);

internal interface ISearchSession : IDisposable
{
    Task<SearchProgress> StepAsync(CancellationToken cancellationToken);
    Task<SearchProgress> GetProgressAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<SearchMatch>> ReadResultsAsync(ulong start, int count, CancellationToken cancellationToken);
    Task<ulong> LowerBoundAsync(ulong zeroBasedLine, CancellationToken cancellationToken);
    Task<IReadOnlyList<MatchRange>> ReadLineMatchesAsync(ulong line, ulong start, int length, CancellationToken cancellationToken);
}

internal sealed class SearchSession(SessionHandle file, SearchHandle search, LogEncoding encoding) : ISearchSession
{
    public Task<SearchProgress> StepAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var registration = cancellationToken.Register(Cancel);
        var progress = NativeCore.SearchStep(file, search);
        cancellationToken.ThrowIfCancellationRequested();
        return ConvertProgress(progress);
    }, cancellationToken);

    public Task<SearchProgress> GetProgressAsync(CancellationToken cancellationToken) =>
        Task.Run(() => ConvertProgress(NativeCore.SearchProgress(search)), cancellationToken);

    private static SearchProgress ConvertProgress(NativeCore.NativeSearchProgress progress) =>
        new(progress.BytesScanned, progress.MatchCount, progress.Complete != 0);

    private void Cancel()
    {
        try { NativeCore.CancelSearch(search); }
        catch (ObjectDisposedException) { }
    }

    public Task<IReadOnlyList<SearchMatch>> ReadResultsAsync(ulong start, int count, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<SearchMatch>>(() =>
        {
            if (count == 0) return [];
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 512);
            var matches = NativeCore.SearchPage(search, start, count);
            var result = new List<SearchMatch>(matches.Length);
            foreach (var match in matches)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var excerpt = Strings.Search_ZeroLength;
                if (match.Length > 0)
                {
                    var buffer = new byte[(int)Math.Min(256UL, match.Length)];
                    var read = NativeCore.Read(file, match.LineStart + match.Offset, buffer);
                    excerpt = LogFormat.DisplayLine(LogFormat.Decode(encoding, buffer.AsSpan(0, read), (ulong)read == match.Length));
                    if ((ulong)read < match.Length) excerpt += Strings.Log_TruncatedLine;
                }
                result.Add(new(match.Index, match.Line + 1, match.Offset, match.Length, excerpt));
            }
            return result;
        }, cancellationToken);

    public Task<IReadOnlyList<MatchRange>> ReadLineMatchesAsync(ulong line, ulong start, int length, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<MatchRange>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return NativeCore.SearchLine(search, line - 1, start, length)
                .Select(match => new MatchRange(match.Index, match.Offset, match.Length)).ToArray();
        }, cancellationToken);

    public Task<ulong> LowerBoundAsync(ulong zeroBasedLine, CancellationToken cancellationToken) =>
        Task.Run(() => NativeCore.SearchLowerBound(search, zeroBasedLine), cancellationToken);

    public void Dispose() => search.Dispose();
}
