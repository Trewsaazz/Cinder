using System.Windows;
using System.Windows.Controls;

namespace Cinder.App.Shell;

public sealed class DocumentTabControl : TabControl
{
    // Keep WPF's default TabItem style from resolving a detached tab's TabControl ancestor.
    protected override DependencyObject GetContainerForItemOverride() => new TabItem { OverridesDefaultStyle = true };
}
