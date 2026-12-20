using System.Windows;
using System.Windows.Controls;

namespace Cinder.App.Theming;

public enum InteractionState
{
    Rest,
    Hover,
    Active,
    Dragging,
}

// Interactive templates set the state of this overlay while their own content and brushes stay live.
public sealed class StateLayer : Control
{
    public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(StateLayer));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(InteractionState), typeof(StateLayer),
        new PropertyMetadata(InteractionState.Rest, (sender, _) =>
        {
            var layer = (StateLayer)sender;
            VisualStateManager.GoToState(layer, layer.State.ToString(), layer.IsLoaded);
        }));

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public InteractionState State
    {
        get => (InteractionState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        VisualStateManager.GoToState(this, State.ToString(), useTransitions: false);
    }
}
