using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Resources;
using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Features.Preferences;

public sealed partial class ThemeColorInput(string key, string label, string hex, Action<ThemeColorInput> onChanged) : ObservableObject
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public bool IsSyntax => Key.StartsWith("Brush.Syntax.", StringComparison.Ordinal);
    public bool IsStatus => Key.StartsWith("Brush.Status.", StringComparison.Ordinal);
    public string Group => IsStatus ? Strings.CustomTheme_Status : IsSyntax ? Strings.CustomTheme_Syntax : Strings.CustomTheme_Palette;
    internal bool IsOverride { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Swatch))]
    public partial string Hex { get; set; } = hex;

    [ObservableProperty]
    public partial bool HasIssue { get; set; }

    public Brush? Swatch => TryColor(out var color) ? PaletteResources.Brush(color) : null;

    internal bool TryColor(out Rgba color)
    {
        try { color = CustomThemeColors.Parse(Hex); return true; }
        catch (FormatException) { color = default; return false; }
    }

    partial void OnHexChanged(string value) => onChanged(this);
}

internal sealed partial class CustomThemeViewModel : ObservableObject
{
    private readonly SettingsStore _store;
    private readonly Stack<CustomThemeColors> _undo = [];
    private CustomThemeColors _draft = null!;
    private CustomThemeColors? _validDraft;
    private bool _updating;
    private CustomThemeColors? _editStart;

    public CustomThemeViewModel(SettingsStore store)
    {
        _store = store;
        var original = store.Current.CustomTheme ?? CustomThemeColors.Starter(store.Current.Theme);
        OriginalPalette = original.Derive();
        Load(original);
    }

    public IReadOnlyList<ThemeChoice> Starters => ThemeChoice.All;

    [ObservableProperty]
    public partial ThemeChoice Starter { get; set; } = null!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllColors))]
    public partial IReadOnlyList<ThemeColorInput> Colors { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllColors))]
    public partial IReadOnlyList<ThemeColorInput> SyntaxColors { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllColors))]
    public partial IReadOnlyList<ThemeColorInput> StatusColors { get; private set; } = [];

    public IReadOnlyList<ThemeColorInput> AllColors => [.. Colors, .. StatusColors, .. SyntaxColors];

    [ObservableProperty]
    public partial ThemeColorInput? SelectedColor { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPalette))]
    public partial Palette? Preview { get; private set; }

    public Palette? OriginalPalette { get; }
    public Palette? ShownPalette => IsComparing ? OriginalPalette : Preview;
    internal CustomThemeColors? ValidDraft => _validDraft;
    internal AppTheme SavedTheme => _store.Current.Theme;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPalette))]
    public partial bool IsComparing { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> Issues { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasAppIssue { get; private set; }

    [ObservableProperty]
    public partial bool HasLogIssue { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    public event EventHandler? Applied;

    partial void OnStarterChanged(ThemeChoice value)
    {
        if (!_updating && value is not null)
            ChangeDraft(CustomThemeColors.Starter(value.Value));
    }

    [RelayCommand]
    private void ResetColors() => ChangeDraft(CustomThemeColors.Starter(Starter.Value));

    [RelayCommand]
    private void ResetSelectedColor()
    {
        if (SelectedColor is not { } input)
            return;
        if (input.IsSyntax || input.IsStatus || input.Key == "Brush.Flame")
        {
            input.IsOverride = false;
            UpdateDraft();
        }
        else
        {
            var starter = CustomThemeColors.Starter(Starter.Value);
            input.Hex = input.Key switch
            {
                "Brush.Surface.Window" => starter.Canvas,
                "Brush.Surface.Panel" => starter.Panel,
                "Brush.Surface.Overlay" => starter.Elevated,
                "Brush.Border.Default" => starter.Border,
                "Brush.Text.Primary" => starter.Text,
                "Brush.Text.Muted" => starter.Muted,
                _ => starter.Accent,
            };
        }
    }

    internal void SelectRole(string key)
    {
        var input = AllColors.FirstOrDefault(c => c.Key == key);
        if (input is not null)
            SelectedColor = input;
    }

    internal void BeginColorEdit() => _editStart ??= _draft;

    internal void EndColorEdit()
    {
        if (_editStart is { } start && start != _draft)
            _undo.Push(start);
        _editStart = null;
        UndoCommand.NotifyCanExecuteChanged();
    }

    private bool CanUndo() => _undo.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (_undo.TryPop(out var previous))
            Load(previous);
        UndoCommand.NotifyCanExecuteChanged();
    }

    private void ChangeDraft(CustomThemeColors value)
    {
        if (_draft == value)
            return;
        _undo.Push(_draft);
        Load(value);
        UndoCommand.NotifyCanExecuteChanged();
    }

    private void Load(CustomThemeColors value)
    {
        var selectedKey = SelectedColor?.Key ?? "Brush.Accent";
        _updating = true;
        try
        {
            var fallback = value.IsDark ? AppTheme.Graphite : AppTheme.Champagne;
            Starter = Starters.First(t => t.Value == (value.BaseTheme is { } theme && Enum.IsDefined(theme) ? theme : fallback));
            var palette = value.Derive() ?? CustomThemeColors.Starter(Starter.Value).Derive()!;
            Colors =
            [
                new("Brush.Surface.Window", Strings.CustomTheme_Canvas, value.Canvas, OnColorChanged),
                new("Brush.Surface.Panel", Strings.CustomTheme_Panel, value.Panel, OnColorChanged),
                new("Brush.Surface.Overlay", Strings.CustomTheme_Elevated, value.Elevated, OnColorChanged),
                new("Brush.Border.Default", Strings.CustomTheme_Border, value.Border, OnColorChanged),
                new("Brush.Text.Primary", Strings.CustomTheme_Text, value.Text, OnColorChanged),
                new("Brush.Text.Muted", Strings.CustomTheme_Muted, value.Muted, OnColorChanged),
                new("Brush.Accent", Strings.CustomTheme_Accent, value.Accent, OnColorChanged),
                new("Brush.Flame", Strings.CustomTheme_Flame, value.Flame ?? palette.Colour("Color.Flame.Mid").ToString(), OnColorChanged)
                    { IsOverride = value.Flame is not null },
            ];
            var statusLabels = new[] { Strings.CustomTheme_Info, Strings.CustomTheme_Success,
                Strings.CustomTheme_Warning, Strings.CustomTheme_Error };
            StatusColors = (value.Status ?? new CustomStatusColors()).Values().Select((entry, i) =>
                new ThemeColorInput(entry.Key, statusLabels[i], entry.Hex ?? palette.Colour(entry.Key).ToString(), OnColorChanged)
                { IsOverride = entry.Hex is not null }).ToList();
            var labels = new[] { Strings.CustomTheme_Keyword, Strings.CustomTheme_String, Strings.CustomTheme_Number,
                Strings.CustomTheme_Comment, Strings.CustomTheme_Type, Strings.CustomTheme_Function,
                Strings.CustomTheme_Parameter, Strings.CustomTheme_Operator, Strings.CustomTheme_SyntaxError };
            SyntaxColors = (value.Syntax ?? new CustomSyntaxColors()).Values().Select((entry, i) =>
                new ThemeColorInput(entry.Key, labels[i], entry.Hex ?? palette.Colour(entry.Key).ToString(), OnColorChanged)
                { IsOverride = entry.Hex is not null }).ToList();
            _draft = value;
            SelectRole(selectedKey);
            IsComparing = false;
            RefreshPalette();
        }
        finally { _updating = false; }
    }

    private void OnColorChanged(ThemeColorInput input)
    {
        if (_updating)
            return;
        if (input.IsSyntax || input.IsStatus || input.Key == "Brush.Flame")
            input.IsOverride = true;
        UpdateDraft();
    }

    private void UpdateDraft()
    {
        string? Status(int index) => StatusColors[index].IsOverride ? StatusColors[index].Hex : null;
        var status = new CustomStatusColors(Status(0), Status(1), Status(2), Status(3));
        string? Syntax(int index) => SyntaxColors[index].IsOverride ? SyntaxColors[index].Hex : null;
        var syntax = new CustomSyntaxColors(Syntax(0), Syntax(1), Syntax(2), Syntax(3), Syntax(4), Syntax(5),
            Syntax(6), Syntax(7), Syntax(8));
        var next = _draft with
        {
            Canvas = Colors[0].Hex, Panel = Colors[1].Hex, Elevated = Colors[2].Hex, Border = Colors[3].Hex,
            Text = Colors[4].Hex, Muted = Colors[5].Hex, Accent = Colors[6].Hex,
            Flame = Colors[7].IsOverride ? Colors[7].Hex : null,
            Status = status.Values().Any(v => v.Hex is not null) ? status : null,
            Syntax = syntax.Values().Any(v => v.Hex is not null) ? syntax : null,
        };
        if (next != _draft && _editStart is null)
            _undo.Push(_draft);
        _draft = next;
        IsComparing = false;
        RefreshPalette();
        UndoCommand.NotifyCanExecuteChanged();
    }

    private void RefreshPalette()
    {
        var palette = _draft.Derive();
        _validDraft = null;
        IReadOnlyList<ContrastFailure> failures = palette is null ? [] : ContrastRules.Check("Custom", palette).ToList();
        var inputs = AllColors;
        string LabelFor(string token) => inputs.FirstOrDefault(c => Matches(c.Key, token))?.Label
            ?? token.Replace("Brush.", "", StringComparison.Ordinal).Replace('.', ' ');
        Issues = failures.Select(f => string.Format(CultureInfo.CurrentCulture, Strings.CustomTheme_ContrastError,
            LabelFor(f.Foreground), LabelFor(f.Background), f.Ratio, f.Required)).ToList();
        Error = palette is null ? Strings.CustomTheme_InvalidColor : Issues.FirstOrDefault();
        foreach (var color in inputs)
            color.HasIssue = !color.TryColor(out _) || failures.Any(f => Matches(color.Key, f.Foreground) || Matches(color.Key, f.Background));
        HasAppIssue = inputs.Any(c => !c.IsSyntax && c.HasIssue);
        HasLogIssue = inputs.Any(c => (c.IsSyntax || c.IsStatus) && c.HasIssue);
        if (palette is not null)
        {
            var wasUpdating = _updating;
            _updating = true;
            try
            {
                if (!Colors[7].IsOverride)
                    Colors[7].Hex = palette.Colour("Color.Flame.Mid").ToString();
                foreach (var color in SyntaxColors.Concat(StatusColors).Where(c => !c.IsOverride))
                    color.Hex = palette.Colour(color.Key).ToString();
            }
            finally { _updating = wasUpdating; }
            _validDraft = failures.Count == 0 ? _draft : null;
        }
        Preview = palette;
        ApplyCommand.NotifyCanExecuteChanged();
    }

    private static bool Matches(string role, string token) => role == token || role switch
    {
        "Brush.Accent" => token.StartsWith("Brush.Accent", StringComparison.Ordinal) || token.StartsWith("Brush.Link", StringComparison.Ordinal)
            || token == "Brush.Text.OnAccent" || token == "Brush.Border.Focus",
        "Brush.Surface.Panel" => token is "Brush.Surface.Input" or "Brush.Surface.Sunken" or "Brush.Editor.CurrentLine" or "Brush.Surface.Selection",
        "Brush.Surface.Overlay" => token is "Brush.Surface.Hover" or "Brush.Surface.Pressed" or "Brush.Tooltip.Background",
        "Brush.Border.Default" => token.StartsWith("Brush.Border.", StringComparison.Ordinal),
        "Brush.Text.Primary" => token is "Brush.Text.Secondary" or "Brush.Text.OnError",
        _ => false,
    };

    private bool CanApply() => !_store.Current.FollowWindowsTheme && _validDraft is not null;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        if (!CanApply())
            return;
        if (!_store.TrySave(_store.Current with { UseCustomTheme = true, CustomTheme = _validDraft }))
        {
            SaveError = Strings.Preferences_SaveError;
            return;
        }
        Applied?.Invoke(this, EventArgs.Empty);
    }
}
