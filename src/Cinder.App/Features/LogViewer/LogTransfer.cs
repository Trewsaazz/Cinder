using System.IO;
using System.Text;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

internal static class LogTransfer
{
    internal const int ExcerptLimit = 1024 * 1024;
    internal delegate Task<IReadOnlyList<LogLine>> ReadPage(ulong start, int count, ulong offset, CancellationToken token);

    internal static async Task ExportAsync(string destination, ReadPage read, ulong start, ulong count,
        IProgress<double>? progress, CancellationToken token)
    {
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 64 * 1024))
                await WriteAsync(writer, read, start, count, progress, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static async Task<string> ExcerptAsync(string source, ReadPage read, ulong firstLine, ulong count,
        CancellationToken token)
    {
        using var writer = new BoundedWriter();
        await writer.WriteLineAsync(string.Format(Strings.Export_ExcerptHeader, source, firstLine, firstLine + count - 1));
        await WriteAsync(writer, read, firstLine - 1, count, null, token);
        return writer.ToString();
    }

    private static async Task WriteAsync(TextWriter writer, ReadPage read, ulong start, ulong count,
        IProgress<double>? progress, CancellationToken token)
    {
        for (ulong done = 0; done < count;)
        {
            token.ThrowIfCancellationRequested();
            var size = (int)Math.Min(64UL, count - done);
            var rows = await read(start + done, size, 0, token);
            if (rows.Count != size) throw new IOException(Strings.Export_SourceChanged);
            foreach (var first in rows)
            {
                var row = first;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var text = row.SourceBytes is { } bytes
                        ? LogFormat.Decode(row.SourceEncoding, bytes, !row.IsTruncated) : row.Text;
                    await writer.WriteAsync(text.AsMemory(), token);
                    if (!row.IsTruncated) break;
                    var offset = row.SliceOffset + (ulong)(row.SourceBytes?.Length ?? 0);
                    if (offset <= row.SliceOffset) throw new IOException(Strings.Export_SourceChanged);
                    var next = await read(start + done, 1, offset, token);
                    if (next.Count != 1 || next[0].Number != row.Number || next[0].SliceOffset != offset)
                        throw new IOException(Strings.Export_SourceChanged);
                    row = next[0];
                }
                await writer.WriteAsync("\n".AsMemory(), token);
                done++;
            }
            progress?.Report(100d * done / count);
        }
    }

    private sealed class BoundedWriter : StringWriter
    {
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (GetStringBuilder().Length + buffer.Length > ExcerptLimit)
                throw new IOException(Strings.Export_ExcerptLimit);
            GetStringBuilder().Append(buffer.Span);
            return Task.CompletedTask;
        }
    }
}
