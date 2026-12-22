using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using Cinder.App.Features.LogViewer;
using Cinder.App.Interop;
using Cinder.App.Resources;

namespace Cinder.App.Features.Archives;

internal static class ArchiveLoader
{
    internal const int BufferSize = 256 * 1024;

    public static bool IsZip(string path) => string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);
    private static bool IsGzip(string path) => string.Equals(Path.GetExtension(path), ".gz", StringComparison.OrdinalIgnoreCase);

    // select and reuse run on the calling UI context. All file and decompression work runs off it.
    public static async Task<LogSource?> PrepareAsync(string path,
        Func<string, IReadOnlyList<ArchiveMember>, ArchiveMember?> select,
        IProgress<string>? progress, CancellationToken token,
        Func<ArchiveMember?, LogSource?>? reuse = null)
    {
        token.ThrowIfCancellationRequested();
        if (IsGzip(path))
        {
            if (reuse?.Invoke(null) is { } existing) return existing.Retain();
            return await Task.Run(() => ExtractGzip(path, progress, token), token);
        }
        if (!IsZip(path)) return reuse?.Invoke(null)?.Retain() ?? LogSource.Local(path);

        using var archive = await Task.Run(() => ZipFile.Open(path, ZipArchiveMode.Read), token);
        var members = await Task.Run(() => Members(archive, token), token);
        if (members.Count == 0) throw new InvalidDataException(Strings.Archive_NoFiles);
        token.ThrowIfCancellationRequested();
        var chosen = members.Count == 1 ? members[0] : select(path, members);
        token.ThrowIfCancellationRequested();
        if (chosen is null) return null;
        if (!members.Contains(chosen)) throw new InvalidDataException(Strings.Archive_InvalidMember);
        if (reuse?.Invoke(chosen) is { } openMember) return openMember.Retain();
        return await Task.Run(() => ExtractZip(path, archive.Entries[chosen.Index], chosen, progress, token), token);
    }

    private static IReadOnlyList<ArchiveMember> Members(ZipArchive archive, CancellationToken token)
    {
        var entries = new List<ArchiveMember>();
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < archive.Entries.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var entry = archive.Entries[index];
            var type = (entry.ExternalAttributes >> 16) & 0xF000;
            if (entry.FullName.Length == 0 || entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\') ||
                (entry.ExternalAttributes & (int)FileAttributes.Directory) != 0 || type is not (0 or 0x8000))
                continue;
            var occurrence = occurrences.GetValueOrDefault(entry.FullName) + 1;
            occurrences[entry.FullName] = occurrence;
            entries.Add(new(index, occurrence, entry.FullName, entry.Length));
        }
        return entries;
    }

    private static LogSource ExtractGzip(string path, IProgress<string>? progress, CancellationToken token)
    {
        using var reader = NativeCore.OpenGzip(path);
        using var source = LogSource.StageArchive(path, null);
        Copy(source, buffer =>
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var (count, complete) = NativeCore.ReadGzip(reader, buffer);
                if (count != 0 || complete) return count;
            }
        }, null, progress, token);
        return source.Retain();
    }

    private static LogSource ExtractZip(string path, ZipArchiveEntry entry, ArchiveMember member,
        IProgress<string>? progress, CancellationToken token)
    {
        if (entry.IsEncrypted) throw new InvalidDataException(Strings.Archive_Encrypted);
        using var input = entry.Open();
        using var source = LogSource.StageArchive(path, member);
        var crc = new Crc32();
        var bytes = Copy(source, buffer =>
        {
            var count = input.Read(buffer);
            crc.Append(buffer.AsSpan(0, count));
            return count;
        }, member.Length, progress, token);
        if (bytes != member.Length || crc.GetCurrentHashAsUInt32() != entry.Crc32)
            throw new InvalidDataException(Strings.Archive_Checksum);
        return source.Retain();
    }

    private static long Copy(LogSource source, Func<byte[], int> read, long? expected,
        IProgress<string>? progress, CancellationToken token)
    {
        var buffer = new byte[BufferSize];
        using var output = new FileStream(source.BackingPath, FileMode.Truncate, FileAccess.Write, FileShare.Read);
        long written = 0;
        var timer = Stopwatch.StartNew();
        progress?.Report(string.Format(Strings.Archive_Extracting, source.Name, written));
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = read(buffer);
            token.ThrowIfCancellationRequested();
            if (count == 0) break;
            written = checked(written + count);
            if (expected is { } length && written > length) throw new InvalidDataException(Strings.Archive_Checksum);
            output.Write(buffer, 0, count);
            if (timer.ElapsedMilliseconds >= 100)
            {
                progress?.Report(string.Format(Strings.Archive_Extracting, source.Name, written));
                timer.Restart();
            }
        }
        token.ThrowIfCancellationRequested();
        return written;
    }
}
