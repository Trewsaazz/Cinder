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
    public const uint ExpectedAbiVersion = 5;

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

    public static unsafe int Read(SessionHandle session, ulong offset, byte[] buffer)
    {
        fixed (byte* pointer = buffer)
        {
            Check(ReadNative(session, offset, pointer, (nuint)buffer.Length, out var written));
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

internal sealed class SessionHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SessionHandle(nint value) : base(true) => SetHandle(value);

    protected override bool ReleaseHandle()
    {
        NativeCore.Free(handle);
        return true;
    }

}
