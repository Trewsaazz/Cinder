using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Cinder.App.Theming;

// How an element enters when it first loads (Motion.Appear).
public enum AppearKind
{
    None,
    Fade,
    Rise,
    Slide,
    Pop,
}

// The richer motion layer (docs/theme.md, section 12): press and hover feedback, entrances, staggered list reveals,
// tree reveals and smooth scrolling. Every behaviour belongs to a MotionTier and reads MotionSettings at play time,
// so it follows the level live; none of them animates data, text input or colour. Animations only touch Opacity and
// RenderTransform, and clear themselves when they finish so styles and triggers keep control of the property.
public static partial class Motion
{
    private const int StaggerStepMs = 24;
    private const int StaggerLimit = 12;
    private const int BatchGapMs = 700;
    private const int BatchWindowMs = 350;
    private const double WheelPixelsPerNotch = 72;

    // Scale and shift share one transform group per element, so effects on the same element do not replace each other.
    private sealed class TransformParts
    {
        public ScaleTransform Scale { get; } = new(1, 1);
        public TranslateTransform Shift { get; } = new();
    }

    private static readonly DependencyProperty PartsProperty =
        DependencyProperty.RegisterAttached("Parts", typeof(TransformParts), typeof(Motion));

    private static TransformParts Parts(FrameworkElement element)
    {
        if (element.GetValue(PartsProperty) is TransformParts parts)
            return parts;

        parts = new TransformParts();
        var group = new TransformGroup();
        group.Children.Add(parts.Scale);
        group.Children.Add(parts.Shift);
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = group;
        element.SetValue(PartsProperty, parts);
        return parts;
    }

    // A null BeginTime means "never start" in WPF, so no delay is an explicit zero.
    private static DoubleAnimation Tween(double from, double to, Duration duration, IEasingFunction easing, TimeSpan? delay = null) =>
        new(from, to, duration) { EasingFunction = easing, BeginTime = delay ?? TimeSpan.Zero };

    private static DoubleAnimation Tween(double to, Duration duration, IEasingFunction easing) =>
        new() { To = to, Duration = duration, EasingFunction = easing };

    // Removes a finished opacity animation so the style or trigger owns the property again.
    private static void ReleaseOpacity(UIElement element) => element.BeginAnimation(UIElement.OpacityProperty, null);

    // ---- Press scale (Feedback) ------------------------------------------------------------------------------

    // A button dips slightly while pressed and springs back with a small overshoot.
    public static readonly DependencyProperty PressScaleProperty = DependencyProperty.RegisterAttached(
        "PressScale", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPressScaleChanged));

    public static bool GetPressScale(DependencyObject element) => (bool)element.GetValue(PressScaleProperty);

    public static void SetPressScale(DependencyObject element, bool value) => element.SetValue(PressScaleProperty, value);

    private static void OnPressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.PreviewMouseLeftButtonDown -= OnPressDown;
        element.PreviewMouseLeftButtonUp -= OnPressUp;
        element.MouseLeave -= OnPressUp;
        element.LostMouseCapture -= OnPressUp;
        if (!(bool)e.NewValue)
            return;

        element.PreviewMouseLeftButtonDown += OnPressDown;
        element.PreviewMouseLeftButtonUp += OnPressUp;
        element.MouseLeave += OnPressUp;
        element.LostMouseCapture += OnPressUp;
    }

    private static void OnPressDown(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { IsEnabled: true } element || !MotionSettings.Current.Plays(MotionTier.Feedback))
            return;

        var target = Math.Min(element.ActualWidth, element.ActualHeight) > 40 ? 0.975 : 0.92;
        var scale = Parts(element).Scale;
        var duration = Scaled(new Duration(TimeSpan.FromMilliseconds(70)));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(target, duration, MotionTokens.Standard));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(target, duration, MotionTokens.Standard));
    }

    private static void OnPressUp(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.GetValue(PartsProperty) is not TransformParts parts || parts.Scale.ScaleX >= 1)
            return;

        if (!MotionSettings.Current.Plays(MotionTier.Feedback))
        {
            parts.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            parts.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            parts.Scale.ScaleX = parts.Scale.ScaleY = 1;
            return;
        }

        var duration = Scaled(new Duration(TimeSpan.FromMilliseconds(260)));
        var spring = MotionTokens.Overshoot;
        parts.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(1, duration, spring));
        parts.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(1, duration, spring));
    }

    // ---- Hover lift (Expressive) -----------------------------------------------------------------------------

    // A card rises a couple of pixels while the pointer is over it.
    public static readonly DependencyProperty HoverLiftProperty = DependencyProperty.RegisterAttached(
        "HoverLift", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnHoverLiftChanged));

    public static bool GetHoverLift(DependencyObject element) => (bool)element.GetValue(HoverLiftProperty);

    public static void SetHoverLift(DependencyObject element, bool value) => element.SetValue(HoverLiftProperty, value);

    private static void OnHoverLiftChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.MouseEnter -= OnLiftEnter;
        element.MouseLeave -= OnLiftLeave;
        if (!(bool)e.NewValue)
            return;

        element.MouseEnter += OnLiftEnter;
        element.MouseLeave += OnLiftLeave;
    }

    private static void OnLiftEnter(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { IsEnabled: true } element && MotionSettings.Current.Plays(MotionTier.Expressive))
            Parts(element).Shift.BeginAnimation(TranslateTransform.YProperty, Tween(-2, Scaled(MotionTokens.Short), MotionTokens.EmphasizedDecelerate));
    }

    private static void OnLiftLeave(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.GetValue(PartsProperty) is not TransformParts parts)
            return;

        if (MotionSettings.Current.Plays(MotionTier.Expressive))
            parts.Shift.BeginAnimation(TranslateTransform.YProperty, Tween(0, Scaled(MotionTokens.Medium), MotionTokens.Standard));
        else
        {
            parts.Shift.BeginAnimation(TranslateTransform.YProperty, null);
            parts.Shift.Y = 0;
        }
    }

    // ---- Appear (Entrance) -----------------------------------------------------------------------------------

    // The element fades in (and rises, slides or pops) once, when it first loads.
    public static readonly DependencyProperty AppearProperty = DependencyProperty.RegisterAttached(
        "Appear", typeof(AppearKind), typeof(Motion), new PropertyMetadata(AppearKind.None, OnAppearChanged));

    public static AppearKind GetAppear(DependencyObject element) => (AppearKind)element.GetValue(AppearProperty);

    public static void SetAppear(DependencyObject element, AppearKind value) => element.SetValue(AppearProperty, value);

    // Milliseconds to wait before Appear starts, so neighbouring elements can enter one after another.
    public static readonly DependencyProperty AppearDelayProperty = DependencyProperty.RegisterAttached(
        "AppearDelay", typeof(double), typeof(Motion), new PropertyMetadata(0d));

    public static double GetAppearDelay(DependencyObject element) => (double)element.GetValue(AppearDelayProperty);

    public static void SetAppearDelay(DependencyObject element, double value) => element.SetValue(AppearDelayProperty, value);

    private static void OnAppearChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.Loaded -= OnAppearLoaded;
        if ((AppearKind)e.NewValue != AppearKind.None)
            element.Loaded += OnAppearLoaded;
    }

    private static void OnAppearLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element)
            return;

        element.Loaded -= OnAppearLoaded; // once: a recycled or re-parented element does not replay it
        if (MotionSettings.Current.Plays(MotionTier.Entrance))
            PlayAppear(element, GetAppear(element), TimeSpan.FromMilliseconds(Math.Max(0, GetAppearDelay(element)) * MotionSettings.Current.Scale));
    }

    private static void PlayAppear(FrameworkElement element, AppearKind kind, TimeSpan delay)
    {
        var duration = Scaled(MotionTokens.Medium);
        var easing = MotionTokens.EmphasizedDecelerate;
        var parts = Parts(element);

        if (delay > TimeSpan.Zero)
            element.Opacity = 0; // hold the start state through the delay, no flash of the finished element

        var fade = Tween(0, 1, duration, easing, delay);
        fade.Completed += (_, _) =>
        {
            ReleaseOpacity(element);
            element.ClearValue(UIElement.OpacityProperty);
        };
        element.BeginAnimation(UIElement.OpacityProperty, fade);

        switch (kind)
        {
            case AppearKind.Rise:
                parts.Shift.BeginAnimation(TranslateTransform.YProperty, Tween(10, 0, duration, easing, delay));
                break;
            case AppearKind.Slide:
                parts.Shift.BeginAnimation(TranslateTransform.XProperty, Tween(20, 0, duration, easing, delay));
                break;
            case AppearKind.Pop:
                parts.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(0.94, 1, duration, easing, delay));
                parts.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(0.94, 1, duration, easing, delay));
                break;
        }
    }

    // ---- Staggered item reveal (Expressive) ------------------------------------------------------------------

    private sealed class RevealBatch
    {
        public long LastLoadedTick;
        public long StartedTick;
        public int Count;
    }

    private static readonly ConditionalWeakTable<ItemsControl, RevealBatch> Batches = new();

    // Items of a list fade up one after another when the list first fills (or refills after a pause). Only the
    // first few rows animate, and only inside a short window, so scrolling a long list never replays it.
    public static readonly DependencyProperty ItemRevealProperty = DependencyProperty.RegisterAttached(
        "ItemReveal", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnItemRevealChanged));

    public static bool GetItemReveal(DependencyObject element) => (bool)element.GetValue(ItemRevealProperty);

    public static void SetItemReveal(DependencyObject element, bool value) => element.SetValue(ItemRevealProperty, value);

    private static void OnItemRevealChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.Loaded -= OnItemLoaded;
        if ((bool)e.NewValue)
            element.Loaded += OnItemLoaded;
    }

    private static void OnItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || !MotionSettings.Current.Plays(MotionTier.Expressive))
            return;

        // The container may be the element itself (a ListBoxItem) or an ancestor of a data template's root.
        DependencyObject? container = element;
        ItemsControl? list = null;
        while (container is not null && (list = ItemsControl.ItemsControlFromItemContainer(container)) is null)
            container = VisualTreeHelper.GetParent(container);
        if (list is null || container is null)
            return;

        var index = list.ItemContainerGenerator.IndexFromContainer(container);
        if (index < 0 || index >= StaggerLimit)
            return;

        var now = Environment.TickCount64;
        var batch = Batches.GetOrCreateValue(list);
        if (now - batch.LastLoadedTick > BatchGapMs)
        {
            batch.StartedTick = now;
            batch.Count = 0;
        }

        batch.LastLoadedTick = now;
        if (now - batch.StartedTick > BatchWindowMs)
            return;

        var step = Scaled(new Duration(TimeSpan.FromMilliseconds(StaggerStepMs))).TimeSpan;
        PlayAppear(element, AppearKind.Rise, step * batch.Count++);
    }

    // ---- Tree reveal (Expressive) ----------------------------------------------------------------------------

    // The children of a tree node ease down and fade in when the node expands.
    public static readonly DependencyProperty ExpandRevealProperty = DependencyProperty.RegisterAttached(
        "ExpandReveal", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnExpandRevealChanged));

    public static bool GetExpandReveal(DependencyObject element) => (bool)element.GetValue(ExpandRevealProperty);

    public static void SetExpandReveal(DependencyObject element, bool value) => element.SetValue(ExpandRevealProperty, value);

    private static void OnExpandRevealChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.IsVisibleChanged -= OnExpandVisibleChanged;
        if ((bool)e.NewValue)
            element.IsVisibleChanged += OnExpandVisibleChanged;
    }

    private static void OnExpandVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement { IsLoaded: true } element || e.NewValue is not true || !MotionSettings.Current.Plays(MotionTier.Expressive))
            return;

        var duration = Scaled(MotionTokens.Short);
        var fade = Tween(0, 1, duration, MotionTokens.EmphasizedDecelerate);
        fade.Completed += (_, _) => ReleaseOpacity(element);
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        Parts(element).Shift.BeginAnimation(TranslateTransform.YProperty, Tween(-6, 0, duration, MotionTokens.EmphasizedDecelerate));
    }

    // ---- Text change fade (Entrance) -------------------------------------------------------------------------

    // A status text that changes eases in instead of swapping instantly. It is for short status lines, never data.
    public static readonly DependencyProperty ChangeFadeProperty = DependencyProperty.RegisterAttached(
        "ChangeFade", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnChangeFadeChanged));

    public static bool GetChangeFade(DependencyObject element) => (bool)element.GetValue(ChangeFadeProperty);

    public static void SetChangeFade(DependencyObject element, bool value) => element.SetValue(ChangeFadeProperty, value);

    private static readonly DependencyPropertyDescriptor? TextDescriptor =
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private static void OnChangeFadeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text)
            return;

        TextDescriptor?.RemoveValueChanged(text, OnTextChanged);
        text.Unloaded -= OnChangeFadeUnloaded;
        if (!(bool)e.NewValue)
            return;

        TextDescriptor?.AddValueChanged(text, OnTextChanged);
        text.Unloaded += OnChangeFadeUnloaded;
    }

    private static void OnChangeFadeUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBlock text)
            TextDescriptor?.RemoveValueChanged(text, OnTextChanged);
    }

    private static void OnTextChanged(object? sender, EventArgs e)
    {
        if (sender is not TextBlock { IsLoaded: true } text || !MotionSettings.Current.Plays(MotionTier.Entrance))
            return;

        var duration = Scaled(MotionTokens.Short);
        var fade = Tween(0.25, 1, duration, MotionTokens.EmphasizedDecelerate);
        fade.Completed += (_, _) => ReleaseOpacity(text);
        text.BeginAnimation(UIElement.OpacityProperty, fade);
        Parts(text).Shift.BeginAnimation(TranslateTransform.YProperty, Tween(3, 0, duration, MotionTokens.EmphasizedDecelerate));
    }

    // ---- Smooth scrolling (Expressive) -----------------------------------------------------------------------

    private sealed class ScrollState
    {
        public double? Target;
    }

    private static readonly ConditionalWeakTable<ScrollViewer, ScrollState> ScrollStates = new();

    // The mouse wheel glides to its target instead of jumping. Lists switch to pixel scrolling so offsets are smooth.
    public static readonly DependencyProperty SmoothScrollProperty = DependencyProperty.RegisterAttached(
        "SmoothScroll", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnSmoothScrollChanged));

    public static bool GetSmoothScroll(DependencyObject element) => (bool)element.GetValue(SmoothScrollProperty);

    public static void SetSmoothScroll(DependencyObject element, bool value) => element.SetValue(SmoothScrollProperty, value);

    private static readonly DependencyProperty AnimatedOffsetProperty = DependencyProperty.RegisterAttached(
        "AnimatedOffset", typeof(double), typeof(Motion),
        new PropertyMetadata(0d, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));

    private static void OnSmoothScrollChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.PreviewMouseWheel -= OnSmoothWheel;
        if (!(bool)e.NewValue)
            return;

        element.PreviewMouseWheel += OnSmoothWheel;
        if (element is ItemsControl)
            VirtualizingPanel.SetScrollUnit(element, ScrollUnit.Pixel);
    }

    private static void OnSmoothWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not FrameworkElement element || e.Handled || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None
            || !MotionSettings.Current.Plays(MotionTier.Expressive))
            return;

        var viewer = element as ScrollViewer ?? FindDescendant<ScrollViewer>(element);
        if (viewer is null || viewer.ScrollableHeight <= 0)
            return;

        var state = ScrollStates.GetOrCreateValue(viewer);
        var from = viewer.VerticalOffset;
        var target = Math.Clamp((state.Target ?? from) - e.Delta / 120d * WheelPixelsPerNotch, 0, viewer.ScrollableHeight);
        state.Target = target;
        e.Handled = true;

        var animation = Tween(from, target, Scaled(new Duration(TimeSpan.FromMilliseconds(260))), MotionTokens.EmphasizedDecelerate);
        animation.Completed += (_, _) =>
        {
            if (state.Target == target)
                state.Target = null;
        };
        viewer.BeginAnimation(AnimatedOffsetProperty, animation);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                return match;
            if (FindDescendant<T>(child) is { } nested)
                return nested;
        }

        return null;
    }
}
