using Cinder.App.Interop;

namespace Cinder.App.Features.Timeline;

internal readonly record struct TimestampRecord(ulong LineNumber, long UnixMicros, ulong ByteOffset = 0);
internal readonly record struct TimestampPage(ulong BytesScanned, bool IsComplete, IReadOnlyList<TimestampRecord> Records);

internal interface ITimestampSession : IDisposable
{
    Task<TimestampPage> StepAsync(CancellationToken token);
}

internal sealed class TimestampSession(SessionHandle file, TimestampHandle cursor) : ITimestampSession
{
    public Task<TimestampPage> StepAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var (bytes, complete, records) = NativeCore.TimestampStep(file, cursor);
        token.ThrowIfCancellationRequested();
        return new TimestampPage(bytes, complete, records.Select(row => new TimestampRecord(row.Line + 1, row.UnixMicros, row.ByteOffset)).ToArray());
    }, token);

    public void Dispose() => cursor.Dispose();
}
