using System.IO;
using Cinder.App.Resources;

namespace Cinder.App.Features.LogViewer;

// One source owns its staged file until all documents and in-flight format changes release it.
internal sealed class LogSource : IDisposable
{
    private readonly object _gate = new();
    private int _references = 1;

    private LogSource(string originalPath, string backingPath, ArchiveMember? member, bool snapshot, IReadOnlyList<string>? mergedPaths = null)
    {
        OriginalPath = originalPath;
        BackingPath = backingPath;
        Member = member;
        IsSnapshot = snapshot;
        MergedPaths = mergedPaths;
    }

    public string OriginalPath { get; }
    public string BackingPath { get; }
    public ArchiveMember? Member { get; }
    public bool IsSnapshot { get; }
    private IReadOnlyList<string>? MergedPaths { get; }
    public bool IsMerged => MergedPaths is not null;
    public string DisplayPath => MergedPaths is { } paths ? string.Format(Strings.Merge_Summary, paths.Count) : Member is { } member
        ? string.Format(Strings.Archive_DisplayPath, OriginalPath, member.Label) : OriginalPath;
    public string PathDetails => MergedPaths is { } paths
        ? string.Join(Environment.NewLine, paths.Select((path, index) => string.Format(Strings.Merge_SourceLabel, index + 1, path)))
        : DisplayPath;
    public string Name => IsMerged ? Strings.Merge_Snapshot : Member is { } member
        ? member.DisplayName : Path.GetFileName(OriginalPath);
    public string MergeLabel => Member is null ? Name : string.Format(Strings.Archive_DisplayPath, Path.GetFileName(OriginalPath), Name);

    public static LogSource Local(string path) => new(path, path, null, false);
    public static LogSource StageArchive(string path, ArchiveMember? member) =>
        new(path, Path.GetTempFileName(), member, true);
    public static LogSource StageMerge(IReadOnlyList<LogSource> sources) =>
        new(string.Empty, Path.GetTempFileName(), null, true, sources.Select(source => source.DisplayPath).ToArray());

    public bool Matches(string path, ArchiveMember? member) => !IsMerged &&
        StringComparer.OrdinalIgnoreCase.Equals(OriginalPath, path) && Member?.Identity == member?.Identity;

    public LogSource Retain()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_references == 0, this);
            _references++;
        }
        return this;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (--_references != 0 || !IsSnapshot) return;
        }
        try { File.Delete(BackingPath); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed record ArchiveMember(int Index, int Occurrence, string Name, long Length)
{
    // Entry names are case-sensitive within an archive. Distinguish duplicate names.
    public string Identity => $"{Occurrence}\0{Name}";
    public string DisplayName => Occurrence > 1
        ? string.Format(Strings.Archive_DuplicateMember, LogFormat.DisplayLine(Name), Occurrence)
        : LogFormat.DisplayLine(Name);
    public string Label => string.Format(Strings.Archive_MemberLabel, DisplayName, Length);
}
