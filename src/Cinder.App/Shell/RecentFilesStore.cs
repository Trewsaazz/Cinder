using System.IO;
using System.Text.Json;

namespace Cinder.App.Shell;

internal interface IRecentFilesStore
{
    IReadOnlyList<string> Load();
    void Save(IReadOnlyList<string> paths);
}

internal sealed class RecentFilesStore(string settingsPath) : IRecentFilesStore
{
    public const int Limit = 12;

    public RecentFilesStore() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cinder", "recent-files.json")) { }

    public IReadOnlyList<string> Load()
    {
        try
        {
            using var stream = File.OpenRead(settingsPath);
            if (stream.Length > 256 * 1024)
                return [];
            return (JsonSerializer.Deserialize<string[]>(stream) ?? [])
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(Limit).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<string> paths)
    {
        var temporary = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(paths));
            File.Move(temporary, settingsPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Opening logs must still work when the recent-files preferences are unavailable.
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
