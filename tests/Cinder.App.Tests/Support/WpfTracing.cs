using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Cinder.App.Tests.Support;

// Turns WPF's binding trace on once, before any test runs. PresentationTraceSources.Refresh() resets
// a cached flag inside WPF (MS.Internal.AvTrace) that other threads read without a lock, so calling
// it from several view tests at once failed now and then with "Nullable object must have a value".
internal static class WpfTracing
{
#pragma warning disable CA2255 // The test assembly is an executable: this runs once, before the first test.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
    }
}
