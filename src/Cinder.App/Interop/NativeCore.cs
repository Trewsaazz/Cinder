using System.Runtime.InteropServices;

namespace Cinder.App.Interop;

// The C API of the Rust core (src/Cinder.Core, docs/architecture.md "The C API"). One method per export,
// no logic: convert, call, convert back. Rust owns what Rust allocates, so anything it returns that needs
// freeing gets a matching *_free method here.
internal static partial class NativeCore
{
    // The version of the C API this app was written against; keep in step with ABI_VERSION in lib.rs.
    public const uint ExpectedAbiVersion = 1;

    [LibraryImport("cinder_core", EntryPoint = "cinder_abi_version")]
    public static partial uint AbiVersion();
}
