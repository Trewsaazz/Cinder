using System.Diagnostics;
using System.IO;
using System.Text;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Timeline;
using Cinder.App.Resources;

namespace Cinder.App.Features.Merge;

// Sort fixed-size references to events, then stream their original byte ranges into a UTF-8 snapshot.
internal static class TimestampMerge
{
    internal const int BatchSize = 64 * 1024;
    internal const int FanIn = 32;
    private const int ReadBytes = 256 * 1024;
    private const long Undated = long.MaxValue;

    private readonly record struct Event(long Time, int Source, ulong Start, ulong End, ulong Line) : IComparable<Event>
    {
        public int CompareTo(Event other)
        {
            var order = Time.CompareTo(other.Time);
            if (order != 0) return order;
            order = Source.CompareTo(other.Source);
            return order != 0 ? order : Start.CompareTo(other.Start);
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write(Time);
            writer.Write(Source);
            writer.Write(Start);
            writer.Write(End);
            writer.Write(Line);
        }
        public static Event Read(BinaryReader reader) => new(reader.ReadInt64(), reader.ReadInt32(),
            reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64());
    }

    public static Task<LogSource> MergeAsync(IReadOnlyList<LogSource> sources, ILogSessionFactory factory,
        IProgress<string>? progress, CancellationToken token, int batchSize = BatchSize, int fanIn = FanIn) =>
        Task.Run(() => MergeCoreAsync(sources, factory, progress, token, batchSize, fanIn), token);

    private static async Task<LogSource> MergeCoreAsync(IReadOnlyList<LogSource> sources, ILogSessionFactory factory,
        IProgress<string>? progress, CancellationToken token, int batchSize, int fanIn)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sources.Count, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, BatchSize);
        ArgumentOutOfRangeException.ThrowIfLessThan(fanIn, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fanIn, FanIn);
        var directory = Directory.CreateTempSubdirectory("cinder-merge-");
        var sessions = new List<ILogSession>(sources.Count);
        try
        {
            foreach (var source in sources)
            {
                token.ThrowIfCancellationRequested();
                var session = await factory.OpenAsync(source.BackingPath, token);
                sessions.Add(session);
                session.RetainBackingFile(source);
            }
            var runNumber = 0;
            string NextRun() => Path.Combine(directory.FullName, $"{runNumber++:D8}.bin");
            var runs = new List<string>();
            var batch = new List<Event>(batchSize);
            long eventCount = 0;
            var clock = Stopwatch.StartNew();

            void Add(Event item)
            {
                if (item.Start >= item.End) return;
                batch.Add(item);
                eventCount++;
                if (batch.Count == batchSize) FlushBatch();
            }

            void FlushBatch()
            {
                if (batch.Count == 0) return;
                token.ThrowIfCancellationRequested();
                batch.Sort();
                var path = NextRun();
                using (var writer = OpenWriter(path))
                    foreach (var item in batch)
                    {
                        token.ThrowIfCancellationRequested();
                        item.Write(writer);
                    }
                runs.Add(path);
                batch.Clear();
            }

            for (var index = 0; index < sessions.Count; index++)
            {
                var session = sessions[index];
                var start = (ulong)session.Format.BomBytes;
                TimestampRecord? previous = null;
                progress?.Report(string.Format(Strings.Merge_Scanning, sources[index].Name, index + 1, sources.Count, 0));
                using var cursor = await session.CreateTimestampAsync(token);
                TimestampPage page;
                do
                {
                    token.ThrowIfCancellationRequested();
                    page = await cursor.StepAsync(token);
                    foreach (var record in page.Records)
                    {
                        token.ThrowIfCancellationRequested();
                        if (previous is { } time)
                            Add(new(time.UnixMicros, index, time.ByteOffset, record.ByteOffset, time.LineNumber));
                        else
                            Add(new(Undated, index, start, record.ByteOffset, 1));
                        previous = record;
                    }
                    if (clock.ElapsedMilliseconds >= 100)
                    {
                        progress?.Report(string.Format(Strings.Merge_Scanning, sources[index].Name, index + 1, sources.Count, page.BytesScanned));
                        clock.Restart();
                    }
                } while (!page.IsComplete);
                if (previous is { } last)
                    Add(new(last.UnixMicros, index, last.ByteOffset, session.Length, last.LineNumber));
                else
                    Add(new(Undated, index, start, session.Length, 1));
            }
            FlushBatch();
            progress?.Report(string.Format(Strings.Merge_Sorting, eventCount));
            while (runs.Count > fanIn)
            {
                var next = new List<string>((runs.Count + fanIn - 1) / fanIn);
                for (var index = 0; index < runs.Count; index += fanIn)
                {
                    token.ThrowIfCancellationRequested();
                    var group = runs.Skip(index).Take(fanIn).ToArray();
                    var path = NextRun();
                    using (var writer = OpenWriter(path))
                        foreach (var item in Ordered(group, token))
                            item.Write(writer);
                    foreach (var run in group) File.Delete(run);
                    next.Add(path);
                }
                runs = next;
            }

            using var output = LogSource.StageMerge(sources);
            using (var stream = new FileStream(output.BackingPath, FileMode.Truncate, FileAccess.Write, FileShare.Read, 64 * 1024))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 64 * 1024) { NewLine = "\n" })
            {
                var cache = new SourceCache(sessions);
                var characters = new char[Encoding.UTF8.GetMaxCharCount(ReadBytes)];
                ulong copied = 0;
                var undatedSection = false;
                var labels = sources.Select((source, index) =>
                    string.Format(Strings.Merge_SourceLabel, index + 1, LogFormat.DisplayLine(source.MergeLabel))).ToArray();
                progress?.Report(string.Format(Strings.Merge_Writing, copied));
                foreach (var item in Ordered(runs, token))
                {
                    token.ThrowIfCancellationRequested();
                    if (item.Time == Undated)
                    {
                        if (!undatedSection)
                        {
                            writer.WriteLine(Strings.Merge_Undated);
                            undatedSection = true;
                        }
                        writer.WriteLine(string.Format(Strings.Merge_Source, labels[item.Source], item.Line));
                    }
                    var suffix = item.Time == Undated ? null : " " + string.Format(Strings.Merge_Source, labels[item.Source], item.Line);
                    var decoder = LogFormat.GetEncoding(sessions[item.Source].Format.Encoding).GetDecoder();
                    var outputEvent = new EventWriter(writer, suffix);
                    var offset = item.Start;
                    while (offset < item.End)
                    {
                        token.ThrowIfCancellationRequested();
                        var window = await cache.GetAsync(item.Source, offset, token);
                        var count = (int)Math.Min((ulong)window.Count, item.End - offset);
                        if (count <= 0) throw new EndOfStreamException();
                        offset += (ulong)count;
                        var chars = decoder.GetChars(window.Array!.AsSpan(window.Offset, count), characters, flush: offset == item.End);
                        outputEvent.Append(characters.AsSpan(0, chars));
                        copied += (ulong)count;
                        if (clock.ElapsedMilliseconds >= 100)
                        {
                            progress?.Report(string.Format(Strings.Merge_Writing, copied));
                            clock.Restart();
                        }
                    }
                    outputEvent.Finish();
                }
            }
            token.ThrowIfCancellationRequested();
            return output.Retain();
        }
        finally
        {
            foreach (var session in sessions) session.Dispose();
            try { directory.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static BinaryWriter OpenWriter(string path) => new(new FileStream(path, FileMode.CreateNew,
        FileAccess.Write, FileShare.None, 64 * 1024));

    private static IEnumerable<Event> Ordered(IReadOnlyList<string> paths, CancellationToken token)
    {
        var readers = new List<BinaryReader>(paths.Count);
        var lengths = new List<long>(paths.Count);
        var queue = new PriorityQueue<int, Event>();
        try
        {
            foreach (var path in paths)
            {
                token.ThrowIfCancellationRequested();
                var reader = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024));
                readers.Add(reader);
                lengths.Add(reader.BaseStream.Length);
                if (lengths[^1] != 0)
                    queue.Enqueue(readers.Count - 1, Event.Read(reader));
            }
            while (queue.TryDequeue(out var index, out var item))
            {
                token.ThrowIfCancellationRequested();
                yield return item;
                var reader = readers[index];
                if (reader.BaseStream.Position < lengths[index])
                    queue.Enqueue(index, Event.Read(reader));
            }
        }
        finally
        {
            foreach (var reader in readers) reader.Dispose();
        }
    }

    // Most chronological sources are read sequentially or interleaved. Bound read-ahead memory
    // even when a merge has many input files or the source order is highly irregular.
    private sealed class SourceCache(IReadOnlyList<ILogSession> sessions)
    {
        private sealed class Page
        {
            public readonly byte[] Bytes = new byte[ReadBytes];
            public int Source = -1;
            public ulong Start;
            public int Length;
            public long LastUsed;
        }

        private readonly Page[] _pages = Enumerable.Range(0, Math.Min(8, sessions.Count)).Select(_ => new Page()).ToArray();
        private long _access;

        public async Task<ArraySegment<byte>> GetAsync(int source, ulong offset, CancellationToken token)
        {
            var page = _pages.FirstOrDefault(p => p.Source == source && offset >= p.Start && offset - p.Start < (ulong)p.Length);
            if (page is null)
            {
                page = _pages.MinBy(p => p.LastUsed)!;
                page.Source = source;
                page.Start = offset / ReadBytes * ReadBytes;
                page.Length = await sessions[source].ReadBytesAsync(page.Start, page.Bytes, page.Bytes.Length, token);
            }
            page.LastUsed = ++_access;
            var start = checked((int)(offset - page.Start));
            return new ArraySegment<byte>(page.Bytes, start, page.Length - start);
        }
    }

    // Preserve continuation content and add the source label at the end of the timestamp header.
    // Normalize CRLF to LF; a bare CR at the end needs an extra CR before the synthetic delimiter.
    private sealed class EventWriter(StreamWriter writer, string? suffix)
    {
        private string? _suffix = suffix;
        private bool _pendingCr;
        private bool _endsWithLf;

        public void Append(ReadOnlySpan<char> chars)
        {
            if (chars.IsEmpty) return;
            if (_pendingCr)
            {
                if (chars[0] != '\n') writer.Write('\r');
                _pendingCr = false;
            }
            while (!chars.IsEmpty)
            {
                var newline = chars.IndexOf('\n');
                if (newline < 0)
                {
                    _pendingCr = chars[^1] == '\r';
                    writer.Write(_pendingCr ? chars[..^1] : chars);
                    _endsWithLf = false;
                    return;
                }
                var line = chars[..newline];
                if (!line.IsEmpty && line[^1] == '\r') line = line[..^1];
                writer.Write(line);
                WriteSuffix();
                writer.Write('\n');
                _endsWithLf = true;
                chars = chars[(newline + 1)..];
            }
        }

        private void WriteSuffix()
        {
            if (_suffix is null) return;
            writer.Write(_suffix);
            _suffix = null;
        }

        public void Finish()
        {
            if (_pendingCr) writer.Write('\r');
            if (_suffix is not null)
            {
                WriteSuffix();
                writer.Write('\n');
            }
            else if (!_endsWithLf)
            {
                if (_pendingCr) writer.Write('\r');
                writer.Write('\n');
            }
        }
    }
}
