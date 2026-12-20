using System.ComponentModel;
using System.Windows;

namespace Cinder.App.Theming;

// The motion level the user chose (Preferences > Appearance), capped by Windows' animation setting
// (SystemParameters.ClientAreaAnimation), so templates, MotionVisualStateManager and code-behind transitions
// follow both live (docs/theme.md, section 12).
public sealed class MotionSettings : INotifyPropertyChanged
{
    private bool _windowAnimations;
    private MotionLevel _level = MotionLevel.High;
    private MotionLevel? _override;

    public static MotionSettings Current { get; } = new();

    private MotionSettings()
    {
        _windowAnimations = SystemParameters.ClientAreaAnimation;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // The user's choice. It does not apply while Windows has animation effects off.
    public MotionLevel Level
    {
        get => _level;
        set
        {
            if (!Enum.IsDefined(value))
                value = MotionLevel.High;
            if (_level == value)
                return;
            var before = EffectiveLevel;
            _level = value;
            Raise(before, nameof(Level));
        }
    }

    // False when Windows has animation effects off; the level is then None whatever the user chose.
    public bool WindowsAnimationsEnabled => _windowAnimations;

    // What actually plays.
    public MotionLevel EffectiveLevel => _override ?? (_windowAnimations ? _level : MotionLevel.None);

    // True when any UI animation should play. Interaction feedback is the lowest tier.
    public bool IsEnabled => EffectiveLevel != MotionLevel.None;

    // Whether an animation of this tier plays now.
    public bool Plays(MotionTier tier) => EffectiveLevel switch
    {
        MotionLevel.High => true,
        MotionLevel.Medium => tier != MotionTier.Expressive,
        MotionLevel.Low => tier == MotionTier.Feedback,
        _ => false,
    };

    // Lower levels are quicker and travel less, so they stay calm without feeling broken.
    public double Scale => EffectiveLevel switch
    {
        MotionLevel.Low => 0.7,
        MotionLevel.Medium => 0.85,
        _ => 1,
    };

    // A token duration at the current level.
    public Duration Scaled(Duration duration) =>
        duration.HasTimeSpan ? new Duration(TimeSpan.FromMilliseconds(duration.TimeSpan.TotalMilliseconds * Scale)) : duration;

    // Lets tests check motion behaviour deterministically without changing OS settings.
    // Disposing the result restores the previous state.
    public IDisposable OverrideForTest(bool enabled) => OverrideLevelForTest(enabled ? MotionLevel.High : MotionLevel.None);

    public IDisposable OverrideLevelForTest(MotionLevel level)
    {
        var previous = _override;
        var before = EffectiveLevel;
        _override = level;
        Raise(before, nameof(EffectiveLevel));
        return new RestoreScope(this, previous);
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.ClientAreaAnimation) || _windowAnimations == SystemParameters.ClientAreaAnimation)
            return;

        var before = EffectiveLevel;
        _windowAnimations = SystemParameters.ClientAreaAnimation;
        Raise(before, nameof(WindowsAnimationsEnabled));
    }

    private void Raise(MotionLevel effectiveBefore, string changed)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(changed));
        if (EffectiveLevel == effectiveBefore)
            return;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EffectiveLevel)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Scale)));
    }

    private sealed class RestoreScope(MotionSettings owner, MotionLevel? previous) : IDisposable
    {
        public void Dispose()
        {
            var before = owner.EffectiveLevel;
            owner._override = previous;
            owner.Raise(before, nameof(EffectiveLevel));
        }
    }
}
