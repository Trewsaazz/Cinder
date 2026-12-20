using System.Windows;

namespace Cinder.App.Theming;

// Control templates animate their state changes with visual states: the control applies its first
// state without a transition (so nothing slides in when a view opens or a container is recycled)
// and later changes with one. This manager drops the transitions while reduced motion is on
// (MotionSettings), so every duration becomes 0. Each template root creates its own instance:
//
//     <VisualStateManager.CustomVisualStateManager>
//         <theming:MotionVisualStateManager />
//     </VisualStateManager.CustomVisualStateManager>
//
// Give each VisualTransition its own Storyboard (To values, Motion.* durations, Easing.* curves).
// WPF's generated transitions (GeneratedDuration alone) run for their duration but leave the
// templates' named transforms and parts where they were, then jump to the new state.
public sealed class MotionVisualStateManager : VisualStateManager
{
    // WPF calls a custom manager even for states the template does not define (a ToggleButton asks
    // for CommonStates such as "Normal" too), with group and state null; like the default manager,
    // ignore those.
    protected override bool GoToStateCore(FrameworkElement control, FrameworkElement stateGroupsRoot, string stateName,
        VisualStateGroup? group, VisualState? state, bool useTransitions) =>
        group is not null && state is not null
        && base.GoToStateCore(control, stateGroupsRoot, stateName, group, state, useTransitions && MotionSettings.Current.IsEnabled);
}
