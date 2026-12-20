using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Cinder.App.Theming;

// Entrance transitions from code (docs/theme.md, section 12). They belong to the Entrance tier, so they play at
// Medium and High, with durations scaled to the level, and are skipped at None and Low or with Windows animations off.
public static partial class Motion
{
    private const double DialogStartScale = 0.97;
    private const double PopupStartScale = 0.96;
    private const double ResultStartOffset = 4;
    private static Duration FadeDuration => Scaled(new Duration(TimeSpan.FromMilliseconds(120)));

    // Set by the Window.Dialog style: the window's content scales 0.97 -> 1 and fades in over 220 ms.
    public static readonly DependencyProperty DialogEntranceProperty = DependencyProperty.RegisterAttached(
        "DialogEntrance", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, OnDialogEntranceChanged));

    public static bool GetDialogEntrance(DependencyObject element) => (bool)element.GetValue(DialogEntranceProperty);

    public static void SetDialogEntrance(DependencyObject element, bool value) => element.SetValue(DialogEntranceProperty, value);

    // Scales 0.96 -> 1 from the anchor edge and fades in over 150 ms when a Popup, ContextMenu or ToolTip opens.
    public static readonly DependencyProperty PopupEntranceProperty = DependencyProperty.RegisterAttached(
        "PopupEntrance", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, OnPopupEntranceChanged));

    public static bool GetPopupEntrance(DependencyObject element) => (bool)element.GetValue(PopupEntranceProperty);

    public static void SetPopupEntrance(DependencyObject element, bool value) => element.SetValue(PopupEntranceProperty, value);

    // Cross-fades TabControl content over 120 ms when the selected tab changes.
    public static readonly DependencyProperty TabContentFadeProperty = DependencyProperty.RegisterAttached(
        "TabContentFade", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, OnTabContentFadeChanged));

    public static bool GetTabContentFade(DependencyObject element) => (bool)element.GetValue(TabContentFadeProperty);

    public static void SetTabContentFade(DependencyObject element, bool value) => element.SetValue(TabContentFadeProperty, value);

    // Fades a side panel's content in over 120 ms when it becomes visible.
    public static readonly DependencyProperty PaneFadeInProperty = DependencyProperty.RegisterAttached(
        "PaneFadeIn", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, OnPaneFadeInChanged));

    public static bool GetPaneFadeIn(DependencyObject element) => (bool)element.GetValue(PaneFadeInProperty);

    public static void SetPaneFadeIn(DependencyObject element, bool value) => element.SetValue(PaneFadeInProperty, value);

    // Fades a result block in and slides Y 4 -> 0 over 200 ms when it becomes visible.
    public static readonly DependencyProperty ResultEntranceProperty = DependencyProperty.RegisterAttached(
        "ResultEntrance", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, OnResultEntranceChanged));

    public static bool GetResultEntrance(DependencyObject element) => (bool)element.GetValue(ResultEntranceProperty);

    public static void SetResultEntrance(DependencyObject element, bool value) => element.SetValue(ResultEntranceProperty, value);

    // Fades the element in while it rises by the given offset; does nothing with reduced motion.
    public static void RiseIn(FrameworkElement element, double offset, Duration duration)
    {
        if (!MotionSettings.Current.Plays(MotionTier.Entrance))
            return;

        duration = Scaled(duration);
        var shift = new TranslateTransform(0, offset);
        element.RenderTransform = shift;
        element.BeginAnimation(UIElement.OpacityProperty, Animate(0, 1, duration));
        shift.BeginAnimation(TranslateTransform.YProperty, Animate(offset, 0, duration));
    }

    private static void OnDialogEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
            return;

        window.Loaded -= OnDialogLoaded;
        if ((bool)e.NewValue)
            window.Loaded += OnDialogLoaded;
    }

    private static void OnDialogLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window { Content: FrameworkElement content } || !MotionSettings.Current.Plays(MotionTier.Entrance))
            return;

        var scale = new ScaleTransform(DialogStartScale, DialogStartScale);
        content.RenderTransformOrigin = new Point(0.5, 0.5);
        content.RenderTransform = scale;

        var duration = Scaled(MotionTokens.Dialog);
        var easing = MotionTokens.EmphasizedDecelerate;
        content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(DialogStartScale, 1, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(DialogStartScale, 1, duration) { EasingFunction = easing });
    }

    private static void OnPopupEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var enabled = (bool)e.NewValue;
        switch (d)
        {
            case Popup popup:
                popup.Opened -= OnPopupOpened;
                if (enabled)
                    popup.Opened += OnPopupOpened;
                break;
            case ContextMenu menu:
                menu.Opened -= OnContextMenuOpened;
                if (enabled)
                    menu.Opened += OnContextMenuOpened;
                break;
            case ToolTip tip:
                tip.Opened -= OnToolTipOpened;
                if (enabled)
                    tip.Opened += OnToolTipOpened;
                break;
        }
    }

    private static void OnPopupOpened(object? sender, EventArgs e)
    {
        if (sender is not Popup { Child: FrameworkElement child } popup)
            return;
        child.UpdateLayout();
        var origin = popup.Placement == PlacementMode.Right ? new Point(0, 0.5) : new Point(0.5, 0);
        AnimatePopupEntrance(child, origin);
    }

    private static void OnContextMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu)
            AnimatePopupEntrance(menu, new Point(0.5, 0));
    }

    private static void OnToolTipOpened(object sender, RoutedEventArgs e)
    {
        if (sender is ToolTip tip)
            AnimatePopupEntrance(tip, new Point(0.5, 0.5));
    }

    private static void AnimatePopupEntrance(FrameworkElement target, Point origin)
    {
        if (!MotionSettings.Current.Plays(MotionTier.Entrance))
        {
            target.BeginAnimation(UIElement.OpacityProperty, null);
            target.Opacity = 1;
            target.RenderTransform = Transform.Identity;
            return;
        }

        var scale = new ScaleTransform(PopupStartScale, PopupStartScale);
        target.RenderTransformOrigin = origin;
        target.RenderTransform = scale;

        var duration = Scaled(MotionTokens.Short);
        var easing = MotionTokens.EmphasizedDecelerate;
        target.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(PopupStartScale, 1, duration) { EasingFunction = easing });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(PopupStartScale, 1, duration) { EasingFunction = easing });
    }

    private static void OnTabContentFadeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TabControl tabs)
            return;

        tabs.SelectionChanged -= OnTabSelectionChanged;
        if ((bool)e.NewValue)
            tabs.SelectionChanged += OnTabSelectionChanged;
    }

    private static void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not TabControl tabs || !ReferenceEquals(e.OriginalSource, tabs) || !tabs.IsLoaded)
            return;
        if (tabs.Template?.FindName("PART_SelectedContentHost", tabs) is not FrameworkElement host)
            return;

        if (!MotionSettings.Current.Plays(MotionTier.Entrance))
        {
            host.BeginAnimation(UIElement.OpacityProperty, null);
            host.Opacity = 1;
            return;
        }

        host.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, FadeDuration) { EasingFunction = MotionTokens.EmphasizedDecelerate });
        if (MotionSettings.Current.Plays(MotionTier.Expressive))
            Parts(host).Shift.BeginAnimation(TranslateTransform.YProperty,
                Tween(6, 0, Scaled(MotionTokens.Short), MotionTokens.EmphasizedDecelerate));
    }

    private static void OnPaneFadeInChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.IsVisibleChanged -= OnPaneIsVisibleChanged;
        if ((bool)e.NewValue)
            element.IsVisibleChanged += OnPaneIsVisibleChanged;
    }

    private static void OnPaneIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement element || e.NewValue is not true)
            return;

        if (!MotionSettings.Current.Plays(MotionTier.Entrance))
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            return;
        }

        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, FadeDuration) { EasingFunction = MotionTokens.Standard });
    }

    private static void OnResultEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.IsVisibleChanged -= OnResultIsVisibleChanged;
        if ((bool)e.NewValue)
            element.IsVisibleChanged += OnResultIsVisibleChanged;
    }

    private static void OnResultIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement element || e.NewValue is not true)
            return;

        if (!MotionSettings.Current.Plays(MotionTier.Entrance))
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            element.RenderTransform = Transform.Identity;
            return;
        }

        var shift = new TranslateTransform(0, ResultStartOffset);
        element.RenderTransform = shift;
        var duration = Scaled(MotionTokens.Medium);
        var easing = MotionTokens.EmphasizedDecelerate;
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(ResultStartOffset, 0, duration) { EasingFunction = easing });
    }

    // A token duration at the current motion level.
    internal static Duration Scaled(Duration duration) => MotionSettings.Current.Scaled(duration);

    private static DoubleAnimation Animate(double from, double to, Duration duration) =>
        new(from, to, duration) { EasingFunction = MotionTokens.Standard };
}
