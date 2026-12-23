using System.IO;
using System.Text.Json;
using Cinder.App.Features.Filters;
using Cinder.App.Features.LogViewer;
using Cinder.App.Resources;

namespace Cinder.App.Shell;

internal sealed record SavedTab(string Path, string? ArchiveMember, LogFormatOptions Format,
    ulong TopLine, ulong SliceOffset, SavedFilter? Filter, string[]? JsonFields);

internal sealed record SavedSession(SavedTab[] Tabs, int Left, int Right, int Active, bool ShowRecent);

internal static class SessionFile
{
    private const int Version = 1;
    private const int MaxBytes = 4 * 1024 * 1024;
    private sealed record Envelope<T>(int Version, T Data);

    internal static void Save<T>(string path, T value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(Version, value),
            new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > MaxBytes) throw new IOException(Strings.Session_Invalid);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal static T Load<T>(string path) where T : class
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new IOException(Strings.Session_Invalid);
        var buffer = new byte[(int)stream.Length];
        stream.ReadExactly(buffer);
        try
        {
            if (JsonSerializer.Deserialize<Envelope<T>>(buffer) is { Version: Version, Data: { } value })
                return value;
        }
        catch (JsonException ex) { throw new IOException(Strings.Session_Invalid, ex); }
        throw new IOException(Strings.Session_Invalid);
    }

    internal static bool IsValid(SavedSession session) =>
        session.Tabs is { Length: > 0 and <= 256 } && session.Tabs.All(tab =>
            tab is not null && !string.IsNullOrWhiteSpace(tab.Path) && Path.IsPathFullyQualified(tab.Path)
            && Enum.IsDefined(tab.Format.Encoding) && Enum.IsDefined(tab.Format.LineMode)
            && (tab.Filter?.IsValid ?? true) && (tab.JsonFields is null || tab.JsonFields.Length <= 64 && tab.JsonFields.All(field => field is not null)))
        && ValidIndex(session.Left, session.Tabs.Length) && ValidIndex(session.Right, session.Tabs.Length)
        && ValidIndex(session.Active, session.Tabs.Length) && (session.Right < 0 || session.Right != session.Left);

    private static bool ValidIndex(int index, int count) => index >= -1 && index < count;
}
