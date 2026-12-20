using Cinder.App.Interop;

namespace Cinder.App.Tests;

// Proves the Rust DLL is built, copied beside the test executable and callable through the C API.
public class CoreInteropTests
{
    [Fact]
    public void TheCoreDll_ReportsTheAbiVersionTheAppExpects() =>
        Assert.Equal(NativeCore.ExpectedAbiVersion, NativeCore.AbiVersion());
}
