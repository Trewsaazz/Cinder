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
    public const uint ExpectedAbiVersion = 3;

    [LibraryImport("cinder_core", EntryPoint = "cinder_abi_version")]
    public static partial uint AbiVersion();

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_open")]
    private static unsafe partial int OpenNative(byte* path, nuint pathLength, out nint session, out ulong length);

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
    }

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_index_next")]
    private static partial int IndexNextNative(SessionHandle session, out NativeIndexProgress progress);

    [LibraryImport("cinder_core", EntryPoint = "cinder_session_read_line")]
    private static unsafe partial int ReadLineNative(SessionHandle session, ulong line, byte* buffer,
        nuint capacity, out nuint written, out uint truncated);

    public static unsafe (SessionHandle Handle, ulong Length) Open(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        fixed (byte* pointer = bytes)
        {
            Check(OpenNative(pointer, (nuint)bytes.Length, out var session, out var length));
            return (new SessionHandle(session), length);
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

    public static (ulong BytesScanned, ulong LineCount, bool Complete) IndexNext(SessionHandle session)
    {
        Check(IndexNextNative(session, out var progress));
        return (progress.BytesScanned, progress.LineCount, progress.Complete != 0);
    }

    public static unsafe (int Written, bool Truncated) ReadLine(SessionHandle session, ulong line, byte[] buffer)
    {
        fixed (byte* pointer = buffer)
        {
            Check(ReadLineNative(session, line, pointer, (nuint)buffer.Length, out var written, out var truncated));
            return (checked((int)written), truncated != 0);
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
