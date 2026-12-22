using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Features.LogViewer;
using Cinder.App.Resources;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cinder.App.Features.Annotations;

internal sealed partial class AnnotationViewModel : ObservableObject
{
    internal const int RuleLimit = 32;
    private readonly string _path;
    private readonly string? _member;
    private readonly AnnotationStore? _store;
    private readonly Func<ulong, Task> _navigate;
    private readonly Action _changed;
    private readonly Dictionary<ulong, LineAnnotation> _lines = [];
    private readonly List<(HighlightRule Rule, Regex? Regex)> _rules = [];

    public AnnotationViewModel(string path, AnnotationStore? store, Func<ulong, Task> navigate, Action changed, string? member = null)
    {
        _path = path; _member = member; _store = store; _navigate = navigate; _changed = changed;
        if (store is null) return;
        try
        {
            var data = store.Load(path, member);
            foreach (var rule in data.Rules) _rules.Add((rule, rule.Compile()));
            foreach (var line in data.Lines) _lines.Add(line.LineNumber, line);
            Publish();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            _rules.Clear(); _lines.Clear(); Publish();
            Error = string.Format(Strings.Annotation_LoadError, error.Message);
        }
    }

    [ObservableProperty] public partial bool IsVisible { get; private set; }
    [ObservableProperty] public partial string Pattern { get; set; } = string.Empty;
    [ObservableProperty] public partial bool MatchCase { get; set; }
    [ObservableProperty] public partial bool UseRegex { get; set; }
    [ObservableProperty] public partial HighlightColour Colour { get; set; }
    [ObservableProperty] public partial HighlightRule? SelectedRule { get; set; }
    [ObservableProperty] public partial IReadOnlyList<HighlightRule> Rules { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<LineAnnotation> Lines { get; private set; } = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(SelectionDescription))]
    public partial ulong SelectedLine { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BookmarkAction))]
    public partial bool IsBookmarked { get; private set; }
    [ObservableProperty] public partial string Note { get; set; } = string.Empty;
    [ObservableProperty] public partial string? Error { get; private set; }
    public IReadOnlyList<HighlightColour> Colours { get; } = Enum.GetValues<HighlightColour>();
    public string BookmarkAction => IsBookmarked ? Strings.Annotation_Unbookmark : Strings.Annotation_Bookmark;
    public bool HasSelection => SelectedLine != 0;
    public string SelectionDescription => HasSelection ? string.Format(Strings.Annotation_Line, SelectedLine) : Strings.Annotation_SelectLine;

    [RelayCommand] private void Show() => IsVisible = !IsVisible;

    [RelayCommand]
    private void AddRule()
    {
        Error = null;
        if (string.IsNullOrEmpty(Pattern) || Pattern.Length > 1024 || _rules.Count >= RuleLimit)
        { Error = Strings.Annotation_RuleLimit; return; }
        try
        {
            var rule = new HighlightRule(Pattern, UseRegex, MatchCase, Colour);
            _rules.Add((rule, rule.Compile()));
            Pattern = string.Empty;
            Save();
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException) { Error = error.Message; }
    }

    [RelayCommand]
    private void RemoveRule()
    {
        if (SelectedRule is not { } selected) return;
        var index = _rules.FindIndex(item => ReferenceEquals(item.Rule, selected));
        if (index < 0) return;
        _rules.RemoveAt(index); SelectedRule = null; Save();
    }

    public void SelectLine(ulong line)
    {
        if (line == SelectedLine) return;
        SelectedLine = line;
        _lines.TryGetValue(line, out var saved);
        IsBookmarked = saved?.Bookmarked ?? false;
        Note = saved?.Note ?? string.Empty;
    }

    [RelayCommand] private void ToggleBookmark()
    {
        if (!HasSelection) return;
        IsBookmarked = !IsBookmarked;
        _lines.TryGetValue(SelectedLine, out var saved);
        SaveLine(saved?.Note ?? string.Empty);
    }

    [RelayCommand] private void SaveNote()
    {
        if (!HasSelection) return;
        if (Note.Length > 4096) { Error = Strings.Annotation_NoteLimit; return; }
        SaveLine(Note);
    }

    [RelayCommand] private void ClearNote() { if (HasSelection) { Note = string.Empty; SaveLine(Note); } }

    private void SaveLine(string note)
    {
        if (!IsBookmarked && string.IsNullOrEmpty(note)) _lines.Remove(SelectedLine);
        else _lines[SelectedLine] = new(SelectedLine, IsBookmarked, note);
        Save();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task NavigateAsync(LineAnnotation? line)
    {
        if (line is null) return;
        SelectLine(line.LineNumber);
        await _navigate(line.LineNumber);
    }

    public LineAnnotation? AnnotationFor(ulong line) => _lines.GetValueOrDefault(line);

    public HighlightRule? Match(LogLine line)
    {
        foreach (var (rule, regex) in _rules)
        {
            try
            {
                if (regex?.IsMatch(line.Text) ?? line.Text.Contains(rule.Pattern, rule.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
                    return rule;
            }
            catch (RegexMatchTimeoutException) { Error = Strings.Annotation_RuleTimeout; }
        }
        return null;
    }

    private void Publish()
    {
        Rules = _rules.Select(item => item.Rule).ToArray();
        Lines = _lines.Values.OrderBy(line => line.LineNumber).ToArray();
    }

    private void Save()
    {
        Publish();
        _changed();
        Error = null;
        try { _store?.Save(_path, new(Rules.ToArray(), Lines.ToArray()), _member); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Error = string.Format(Strings.Annotation_SaveError, error.Message); }
    }
}
