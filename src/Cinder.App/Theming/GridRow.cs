using System.Windows;

namespace Cinder.App.Theming;

// A data grid row's staged edit, for the theme to show (docs/theme.md, section 10): a very subtle
// background, a 3 px mark on the left edge and an icon in the row number column.
public enum RowEditState
{
    None,
    Modified,
    Added,
    Deleted,
}

public static class GridRow
{
    // Set on a DataGridRow by the view's row style; Theming/Controls/DataGrid.xaml reads it.
    public static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State", typeof(RowEditState), typeof(GridRow), new FrameworkPropertyMetadata(RowEditState.None));

    public static RowEditState GetState(DependencyObject element) => (RowEditState)element.GetValue(StateProperty);

    public static void SetState(DependencyObject element, RowEditState value) => element.SetValue(StateProperty, value);
}
