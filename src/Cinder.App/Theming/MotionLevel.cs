namespace Cinder.App.Theming;

// How animated the app is (Preferences > Appearance). None snaps every transition to its end state.
public enum MotionLevel
{
    None,
    Low,
    Medium,
    High,
}

// What an animation is for. It plays at its tier's level or above (docs/theme.md, section 12).
public enum MotionTier
{
    // Immediate response to the user: hover, press, focus, toggles, the tab indicator. Low and above.
    Feedback,

    // Things appearing or leaving: dialogs, menus, toasts, panels, page switches, results. Medium and above.
    Entrance,

    // Polish: staggered reveals, tree expansion, hover lift, smooth scrolling. High only.
    Expressive,
}
