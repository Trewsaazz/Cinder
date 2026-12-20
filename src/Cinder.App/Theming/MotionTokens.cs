using System.Windows;
using System.Windows.Media.Animation;

namespace Cinder.App.Theming;

// The motion tokens of docs/theme.md, section 12: the single source for durations and curves.
// Motion.xaml exposes them to XAML (Motion.*, Easing.*); code-behind transitions use them directly.
public static class MotionTokens
{
    // Hover entrance and keyboard focus.
    public static Duration Micro { get; } = Milliseconds(90);

    // Disclosure, toggles, inputs, and popup entrances.
    public static Duration Short { get; } = Milliseconds(150);

    // Tab indicator and result entrances.
    public static Duration Medium { get; } = Milliseconds(200);

    // Upper end of interaction transitions.
    public static Duration Long { get; } = Milliseconds(250);

    // Dialog and launcher entrance.
    public static Duration Dialog { get; } = Milliseconds(220);

    // Moving segment on the activity line.
    public static Duration ActivityPass { get; } = Milliseconds(1400);

    // One pass of the indeterminate progress bar's shimmer (used in ControlGallery).
    public static Duration Shimmer { get; } = Milliseconds(1600);

    // One leg of the welcome page's ambient glow drift (ambient effects may exceed 300 ms).
    public static Duration Glow { get; } = Milliseconds(24000);

    // Standard: cubic-bezier(0.2, 0, 0, 1).
    public static IEasingFunction Standard { get; } = new CubicBezierEase(0.2, 0, 0, 1);

    // Emphasized decelerate: cubic-bezier(0.05, 0.7, 0.1, 1), for entrances and activity completion.
    public static IEasingFunction EmphasizedDecelerate { get; } = new CubicBezierEase(0.05, 0.7, 0.1, 1);

    // Emphasized accelerate: cubic-bezier(0.3, 0, 0.8, 0.15), for exits.
    public static IEasingFunction EmphasizedAccelerate { get; } = new CubicBezierEase(0.3, 0, 0.8, 0.15);

    // Overshoot: settles slightly past the end and back, for knobs and other things that should feel sprung.
    public static IEasingFunction Overshoot { get; } = Frozen(new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut });

    // Exit alias of EmphasizedAccelerate.
    public static IEasingFunction Exit => EmphasizedAccelerate;

    private static Duration Milliseconds(double value) => new(TimeSpan.FromMilliseconds(value));

    // A Freezable shared by every window and thread must be frozen first.
    private static IEasingFunction Frozen(BackEase ease)
    {
        ease.Freeze();
        return ease;
    }
}
