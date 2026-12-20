using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Cinder.App.Theming;

// A 2 px flame-coloured activity line at the top edge of an island or dialog (docs/theme.md, section 12).
// Decorative: hidden from UI Automation; running work stays announced by the view's status text.
[TemplatePart(Name = "PART_Root", Type = typeof(FrameworkElement))]
[TemplatePart(Name = "PART_Segment", Type = typeof(FrameworkElement))]
[TemplatePart(Name = "PART_FullBar", Type = typeof(FrameworkElement))]
[TemplatePart(Name = "PART_SegmentShift", Type = typeof(TranslateTransform))]
[TemplatePart(Name = "PART_FullScale", Type = typeof(ScaleTransform))]
public sealed class ActivityLine : Control
{
    public static readonly DependencyProperty IsRunningProperty = DependencyProperty.Register(
        nameof(IsRunning), typeof(bool), typeof(ActivityLine),
        new PropertyMetadata(false, (sender, args) => ((ActivityLine)sender).OnIsRunningChanged((bool)args.OldValue, (bool)args.NewValue)));

    private FrameworkElement? _root;
    private FrameworkElement? _segment;
    private FrameworkElement? _fullBar;
    private TranslateTransform? _segmentShift;
    private ScaleTransform? _fullScale;
    private Storyboard? _passStoryboard;
    private Storyboard? _endStoryboard;
    private bool _wasRunning;

    static ActivityLine()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(ActivityLine), new FrameworkPropertyMetadata(typeof(ActivityLine)));
    }

    public ActivityLine()
    {
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) =>
        {
            if (IsRunning && MotionSettings.Current.IsEnabled)
                StartRunningAnimation();
        };
    }

    public bool IsRunning
    {
        get => (bool)GetValue(IsRunningProperty);
        set => SetValue(IsRunningProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DecorativeAutomationPeer(this);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _root = GetTemplateChild("PART_Root") as FrameworkElement;
        _segment = GetTemplateChild("PART_Segment") as FrameworkElement;
        _fullBar = GetTemplateChild("PART_FullBar") as FrameworkElement;
        _segmentShift = GetTemplateChild("PART_SegmentShift") as TranslateTransform;
        _fullScale = GetTemplateChild("PART_FullScale") as ScaleTransform;
        SyncState(animateEnd: false);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        MotionSettings.Current.PropertyChanged += OnMotionChanged;
        SyncState(animateEnd: false);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        MotionSettings.Current.PropertyChanged -= OnMotionChanged;
        StopAnimations();
    }

    private void OnMotionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MotionSettings.IsEnabled))
            return;

        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished || !Dispatcher.Thread.IsAlive)
        {
            MotionSettings.Current.PropertyChanged -= OnMotionChanged;
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsLoaded)
                    SyncState(animateEnd: false);
            });
            return;
        }

        SyncState(animateEnd: false);
    }

    private void OnIsRunningChanged(bool oldValue, bool newValue)
    {
        _wasRunning = oldValue;
        SyncState(animateEnd: oldValue && !newValue);
    }

    private void SyncState(bool animateEnd)
    {
        if (_root is null || _segment is null || _fullBar is null || _fullScale is null)
            return;

        StopAnimations();

        if (IsRunning)
        {
            _root.Visibility = Visibility.Visible;
            _root.Opacity = 1;
            if (!MotionSettings.Current.IsEnabled)
            {
                _segment.Visibility = Visibility.Collapsed;
                _fullBar.Visibility = Visibility.Visible;
                _fullScale.ScaleX = 1;
                return;
            }

            StartRunningAnimation();
            return;
        }

        if (animateEnd && IsLoaded && MotionSettings.Current.IsEnabled)
        {
            StartCompletionAnimation();
            return;
        }

        _segment.Visibility = Visibility.Collapsed;
        _fullBar.Visibility = Visibility.Collapsed;
        _root.Opacity = 0;
        _root.Visibility = Visibility.Collapsed;
    }

    private void StartRunningAnimation()
    {
        if (_root is null || _segment is null || _fullBar is null || _segmentShift is null)
            return;

        StopAnimations();
        _fullBar.Visibility = Visibility.Collapsed;
        _segment.Visibility = Visibility.Visible;

        var width = ActualWidth > 0 ? ActualWidth : 400;
        var segmentWidth = width * 0.4;
        _segment.Width = segmentWidth;

        // 1400 ms pass + 200 ms pause = 1600 ms cycle.
        var pass = new DoubleAnimation(-segmentWidth, width, MotionTokens.ActivityPass)
        {
            EasingFunction = MotionTokens.Standard,
        };
        Storyboard.SetTarget(pass, _segment);
        Storyboard.SetTargetProperty(pass, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"));

        var storyboard = new Storyboard
        {
            Duration = new Duration(TimeSpan.FromMilliseconds(1600)),
            RepeatBehavior = RepeatBehavior.Forever,
        };
        storyboard.Children.Add(pass);
        _passStoryboard = storyboard;
        storyboard.Begin(_root, isControllable: true);
    }

    private void StartCompletionAnimation()
    {
        if (_root is null || _segment is null || _fullBar is null || _fullScale is null)
            return;

        _segment.Visibility = Visibility.Collapsed;
        _fullBar.Visibility = Visibility.Visible;
        _root.Visibility = Visibility.Visible;
        _root.Opacity = 1;
        _fullScale.ScaleX = 0.4;

        var widen = new DoubleAnimation(0.4, 1.0, MotionTokens.Medium)
        {
            EasingFunction = MotionTokens.EmphasizedDecelerate,
        };
        Storyboard.SetTarget(widen, _fullBar);
        Storyboard.SetTargetProperty(widen, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleX)"));

        var fade = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(300)))
        {
            BeginTime = TimeSpan.FromMilliseconds(200),
            EasingFunction = MotionTokens.Standard,
        };
        Storyboard.SetTarget(fade, _root);
        Storyboard.SetTargetProperty(fade, new PropertyPath(OpacityProperty));

        var storyboard = new Storyboard();
        storyboard.Children.Add(widen);
        storyboard.Children.Add(fade);
        storyboard.Completed += (_, _) =>
        {
            if (!IsRunning && _root is not null)
            {
                _fullBar.Visibility = Visibility.Collapsed;
                _root.Visibility = Visibility.Collapsed;
            }
        };
        _endStoryboard = storyboard;
        storyboard.Begin(_root, isControllable: true);
    }

    private void StopAnimations()
    {
        if (_root is not null)
        {
            _passStoryboard?.Stop(_root);
            _endStoryboard?.Stop(_root);
        }
        _passStoryboard = null;
        _endStoryboard = null;
    }

    private sealed class DecorativeAutomationPeer(ActivityLine owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}

// Attached Activity.IsRunning for Border.Pane and Window.Dialog hosts.
public static class Activity
{
    public static readonly DependencyProperty IsRunningProperty = DependencyProperty.RegisterAttached(
        "IsRunning", typeof(bool), typeof(Activity),
        new PropertyMetadata(false, OnIsRunningChanged));

    private static readonly DependencyProperty LineProperty = DependencyProperty.RegisterAttached(
        "Line", typeof(ActivityLine), typeof(Activity));

    public static bool GetIsRunning(DependencyObject element) => (bool)element.GetValue(IsRunningProperty);

    public static void SetIsRunning(DependencyObject element, bool value) => element.SetValue(IsRunningProperty, value);

    private static void OnIsRunningChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border)
            return;

        var line = (ActivityLine?)border.GetValue(LineProperty);
        if (line is null)
        {
            line = new ActivityLine { IsRunning = (bool)e.NewValue };
            border.SetValue(LineProperty, line);
            void Attach()
            {
                if (AdornerLayer.GetAdornerLayer(border) is { } layer)
                    layer.Add(new TopEdgeAdorner(border, line));
            }
            if (border.IsLoaded)
                Attach();
            else
                border.Loaded += (_, _) => Attach();
        }
        else
        {
            line.IsRunning = (bool)e.NewValue;
        }
    }

    private sealed class TopEdgeAdorner : Adorner
    {
        private readonly ActivityLine _line;

        public TopEdgeAdorner(UIElement adornedElement, ActivityLine line) : base(adornedElement)
        {
            _line = line;
            AddVisualChild(_line);
            IsHitTestVisible = false;
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _line;

        protected override Size MeasureOverride(Size constraint)
        {
            _line.Measure(new Size(AdornedElement.RenderSize.Width, 2));
            return new Size(AdornedElement.RenderSize.Width, 2);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _line.Arrange(new Rect(0, 0, AdornedElement.RenderSize.Width, 2));
            return finalSize;
        }
    }
}
