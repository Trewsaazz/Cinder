using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Cinder.App.Resources;

namespace Cinder.App.Interop;

// The C API of the Rust core (src/Cinder.Core, docs/architecture.md "The C API"). One method per export,
// no logic: convert, call, convert back. Rust owns what Rust allocates, so anything it returns that needs
// freeing gets a matching *_free method here.
internal static partial class NativeCore
{
    // The version of the C API this app was written against; keep in step with ABI_VERSION in lib.rs.
    public const uint ExpectedAbiVersion = 10;

    [LibraryImport("cinder_core", EntryPoint = "cinder_gzip_open")]
    private static unsafe partial int GzipOpenNative(byte* path, nuint length, out nint reader);
    [LibraryImport("cinder_core", EntryPoint = "cinder_gzip_read")]
    private static unsafe partial int GzipReadNative(GzipHandle reader, byte* buffer, nuint capacity, out nuint written, out uint complete);
    [LibraryImport("cinder_core", EntryPoint = "cinder_gzip_free")]
    internal static partial void FreeGzip(nint reader);

    public static unsafe GzipHandle OpenGzip(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        fixed (byte* pointer = bytes)
        {
            Check(GzipOpenNative(pointer, (nuint)bytes.Length, out var reader));
            return new GzipHandle(reader);
        }
    }

    public static unsafe (int Count, bool Complete) ReadGzip(GzipHandle reader, byte[] buffer)
    {
        fixed (byte* pointer = buffer)
        {
            Check(GzipReadNative(reader, pointer, (nuint)buffer.Length, out var written, out var complete));
            return (checked((int)written), complete != 0);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeTimestampRecord { public ulong Line; public long UnixMicros; public ulong ByteOffset; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeTimestampProgress { public ulong BytesScanned; public uint Complete; }

    [LibraryImport("cinder_core", EntryPoint = "cinder_timestamp_new")]
    private static partial int TimestampNewNative(SessionHandle session, out nint cursor);
    [LibraryImport("cinder_core", EntryPoint = "cinder_timestamp_step")]
    private static unsafe partial int TimestampStepNative(SessionHandle session, TimestampHandle cursor,
        NativeTimestampRecord* records, nuint capacity, out NativeTimestampProgress progress, out nuint written);
    [LibraryImport("cinder_core", EntryPoint = "cinder_timestamp_free")]
    internal static partial void FreeTimestamp(nint cursor);

    public static TimestampHandle NewTimestamp(SessionHandle session)
    {
        Check(TimestampNewNative(session, out var cursor));
        return new TimestampHandle(cursor);
    }

    public static unsafe (ulong BytesScanned, bool Complete, NativeTimestampRecord[] Records) TimestampStep(SessionHandle session, TimestampHandle cursor)
    {
        var records = new NativeTimestampRecord[512];
        fixed (NativeTimestampRecord* pointer = records)
        {
            Check(TimestampStepNative(session, cursor, pointer, (nuint)records.Length, out var progress, out var written));
            Array.Resize(ref records, checked((int)written));
            return (progress.BytesScanned, progress.Complete != 0, records);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeSearchProgress
    {
        public ulong BytesScanned;
        public ulong MatchCount;
        public uint Complete;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeSearchMatch
    {
        public ulong Index;
        public ulong Line;
        public ulong LineStart;
        public ulong Offset;
        public ulong Length;
    }

    [LibraryImport("cinder_core", EntryPoint = "cinder_search_new")]
    private static unsafe partial int SearchNewNative(SessionHandle session, byte* query, nuint length, uint flags, out nint search);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_step")]
    private static partial int SearchStepNative(SessionHandle session, SearchHandle search, out NativeSearchProgress progress);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_progress")]
    private static partial int SearchProgressNative(SearchHandle search, out NativeSearchProgress progress);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_page")]
    private static unsafe partial int SearchPageNative(SearchHandle search, ulong start, NativeSearchMatch* buffer, nuint capacity, out nuint written);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_lower_bound")]
    private static partial int SearchLowerBoundNative(SearchHandle search, ulong line, out ulong ordinal);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_line_matches")]
    private static unsafe partial int SearchLineNative(SearchHandle search, ulong line, ulong start, ulong end, NativeSearchMatch* buffer, nuint capacity, out nuint written);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_cancel")]
    internal static partial void CancelSearch(SearchHandle search);
    [LibraryImport("cinder_core", EntryPoint = "cinder_search_free")]
    internal static partial void FreeSearch(nint search);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeFormatInfo
    {
        public uint Encoding;
        public uint DetectedEndings;
        public uint BomBytes;
    }

    [LibraryImport("cinder_core", EntryPoint = "cinder_abi_version")]
    public static partial uint AbiVersion();

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_open")]
    private static unsafe partial int OpenNative(byte* path, nuint pathLength, uint encoding, uint lineMode,
        out nint session, out ulong length, out NativeFormatInfo format);

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_read")]
    private static unsafe partial int ReadNative(SessionHandle session, ulong offset, byte* buffer, nuint capacity, out nuint written);

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_free")]
    internal static partial void Free(nint session);

    [LibraryImport("cinder_core", EntryPoint = "cinder_last_error")]
    private static unsafe partial nuint LastError(byte* buffer, nuint capacity);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeIndexProgress
    {
        public ulong BytesScanned;
        public ulong LineCount;
        public uint Complete;
        public uint DetectedEndings;
    }

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_refresh")]
    private static partial int RefreshNative(SessionHandle session, out uint change, out ulong length);

    public static (uint Change, ulong Length) Refresh(SessionHandle session)
    {
        Check(RefreshNative(session, out var change, out var length));
        return (change, length);
    }

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_index_next")]
    private static partial int IndexNextNative(SessionHandle session, out NativeIndexProgress progress);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeLineSlice
    {
        public ulong Length;
        public ulong Offset;
        public nuint Written;
    }

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_read_line")]
    private static unsafe partial int ReadLineNative(SessionHandle session, ulong line, ulong offset, byte* buffer,
        nuint capacity, out NativeLineSlice result);

    public static unsafe (SessionHandle Handle, ulong Length, NativeFormatInfo Format) Open(string path, uint encoding, uint lineMode)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        fixed (byte* pointer = bytes)
        {
            Check(OpenNative(pointer, (nuint)bytes.Length, encoding, lineMode, out var session, out var length, out var format));
            return (new SessionHandle(session), length, format);
        }
    }

    public static unsafe int Read(SessionHandle session, ulong offset, byte[] buffer, int? count = null)
    {
        var capacity = count ?? buffer.Length;
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, buffer.Length);
        fixed (byte* pointer = buffer)
        {
            Check(ReadNative(session, offset, pointer, (nuint)capacity, out var written));
            return checked((int)written);
        }
    }

    public static (ulong BytesScanned, ulong LineCount, bool Complete, uint DetectedEndings) IndexNext(SessionHandle session)
    {
        Check(IndexNextNative(session, out var progress));
        return (progress.BytesScanned, progress.LineCount, progress.Complete != 0, progress.DetectedEndings);
    }

    public static unsafe NativeLineSlice ReadLine(SessionHandle session, ulong line, ulong offset, byte[] buffer)
    {
        fixed (byte* pointer = buffer)
        {
            Check(ReadLineNative(session, line, offset, pointer, (nuint)buffer.Length, out var result));
            return result;
        }
    }

    public static unsafe SearchHandle NewSearch(SessionHandle session, string query, uint flags)
    {
        var bytes = Encoding.UTF8.GetBytes(query);
        fixed (byte* pointer = bytes)
        {
            Check(SearchNewNative(session, pointer, (nuint)bytes.Length, flags, out var search));
            return new SearchHandle(search);
        }
    }

    public static NativeSearchProgress SearchStep(SessionHandle session, SearchHandle search)
    {
        Check(SearchStepNative(session, search, out var progress));
        return progress;
    }

    public static NativeSearchProgress SearchProgress(SearchHandle search)
    {
        Check(SearchProgressNative(search, out var progress));
        return progress;
    }

    public static unsafe NativeSearchMatch[] SearchPage(SearchHandle search, ulong start, int count)
    {
        var results = new NativeSearchMatch[count];
        fixed (NativeSearchMatch* buffer = results)
        {
            Check(SearchPageNative(search, start, buffer, (nuint)results.Length, out var written));
            Array.Resize(ref results, checked((int)written));
        }
        return results;
    }

    public static ulong SearchLowerBound(SearchHandle search, ulong line)
    {
        Check(SearchLowerBoundNative(search, line, out var ordinal));
        return ordinal;
    }

    public static unsafe NativeSearchMatch[] SearchLine(SearchHandle search, ulong line, ulong start, int length)
    {
        var results = new NativeSearchMatch[length + 2];
        fixed (NativeSearchMatch* buffer = results)
        {
            Check(SearchLineNative(search, line, start, start + (ulong)length, buffer, (nuint)results.Length, out var written));
            Array.Resize(ref results, checked((int)written));
        }
        return results;
    }

    private static unsafe void Check(int code)
    {
        if (code == 0)
            return;
        var length = LastError(null, 0);
        var message = Strings.Log_CoreError;
        if (length != 0)
        {
            var bytes = new byte[checked((int)length)];
            fixed (byte* pointer = bytes)
                LastError(pointer, length);
            message = Encoding.UTF8.GetString(bytes);
        }
        throw new CoreException(message);
    }
}

internal sealed class GzipHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public GzipHandle(nint value) : base(true) => SetHandle(value);
    protected override bool ReleaseHandle() { NativeCore.FreeGzip(handle); return true; }
}

internal sealed class TimestampHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public TimestampHandle(nint value) : base(true) => SetHandle(value);
    protected override bool ReleaseHandle() { NativeCore.FreeTimestamp(handle); return true; }
}

internal sealed class SearchHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SearchHandle(nint value) : base(true) => SetHandle(value);
    protected override bool ReleaseHandle() { NativeCore.FreeSearch(handle); return true; }
}

internal sealed class SessionHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    private IDisposable? _backingLifetime;

    public SessionHandle(nint value) : base(true) => SetHandle(value);

    // Keep staged data alive until the last in-flight P/Invoke releases the native session.
    internal void OwnBackingLifetime(IDisposable lifetime) => _backingLifetime = lifetime;

    protected override bool ReleaseHandle()
    {
        NativeCore.Free(handle);
        _backingLifetime?.Dispose();
        return true;
    }
}
