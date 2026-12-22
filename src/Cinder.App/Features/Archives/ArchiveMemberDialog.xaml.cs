using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cinder.App.Features.LogViewer;

namespace Cinder.App.Features.Archives;

public partial class ArchiveMemberDialog : Window
{
    internal ArchiveMemberDialog(string path, IReadOnlyList<ArchiveMember> members)
    {
        InitializeComponent();
        DataContext = new { ArchivePath = path, Members = members };
        MembersList.SelectedIndex = 0;
    }

    internal ArchiveMember? SelectedMember => MembersList.SelectedItem as ArchiveMember;

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (SelectedMember is not null) DialogResult = true;
    }

    private void OnMemberDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject element &&
            ItemsControl.ContainerFromElement(MembersList, element) is ListBoxItem { IsSelected: true })
            OnOpen(sender, e);
    }
}
