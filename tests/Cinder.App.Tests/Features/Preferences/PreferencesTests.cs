using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Cinder.App.Features.Preferences;
using Cinder.App.Shell;
using Cinder.App.Tests.Features.LogViewer;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Features.Preferences;

public sealed class PreferencesTests
{
    [Fact]
    public void EditorOpensFromPreferencesAndReturnsToTheLastBuiltIn() => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        var directory = Directory.CreateTempSubdirectory("cinder-editor-");
        var store = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
        var model = new PreferencesViewModel(store);
        var themes = new ThemeService(new ResourceDictionary());
        store.Changed += (_, _) => store.Current.Apply(themes, () => false);
        var preferences = new PreferencesDialog(model, themes) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(preferences.Resources, AppTheme.Forge);
        using var motion = MotionSettings.Current.OverrideForTest(false);
        try
        {
            preferences.Show();
            model.Theme = ThemeChoice.All.Single(item => item.Value == AppTheme.Nord);
            preferences.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                var editor = preferences.OwnedWindows.OfType<CustomThemeDialog>().Single();
                try
                {
                    var draft = (CustomThemeViewModel)editor.DataContext;
                    draft.Starter = ThemeChoice.All.Single(item => item.Value == AppTheme.Ignition);
                    draft.ApplyCommand.Execute(null);
                }
                finally
                {
                    if (editor.IsVisible) editor.Close();
                }
            });
            preferences.OpenCustomThemeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(model.CustomActive);
            Assert.Null(preferences.ThemeTiles.SelectedItem);
            Assert.Equal(AppTheme.Ignition, themes.CurrentCustom!.BaseTheme);
            model.FollowWindowsTheme = true;
            Assert.False(preferences.OpenCustomThemeButton.IsEnabled);
            Assert.Null(themes.CurrentCustom);
            model.FollowWindowsTheme = false;
            Assert.Equal(AppTheme.Ignition, themes.CurrentCustom!.BaseTheme);
            model.UseBuiltInThemeCommand.Execute(null);
            Assert.Equal(AppTheme.Nord, themes.Current);
            Assert.Null(themes.CurrentCustom);
            Assert.Equal(model.Theme, preferences.ThemeTiles.SelectedItem);
            Assert.Empty(errors.Messages);
        }
        finally
        {
            preferences.Close();
            directory.Delete(recursive: true);
        }
    });

    [Fact]
    public void ShortcutAndGroupedPickerSwitchAnOpenWindowWithoutReopeningTheLog() => Sta.Run(() =>
    {
        using var errors = new BindingErrors();
        var directory = Directory.CreateTempSubdirectory("cinder-picker-");
        var store = new SettingsStore(Path.Combine(directory.FullName, "settings.json"));
        var dialogs = new FakeDialogService();
        var shell = new ShellViewModel(new FakeLogSessionFactory(), dialogs, new FakeRecentFilesStore());
        var window = new MainWindow(shell) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(window.Resources, AppTheme.Forge);
        var themes = new ThemeService(window.Resources);
        var preferences = new PreferencesDialog(new PreferencesViewModel(store), themes) { ShowActivated = false, Left = -10000, Top = -10000 };
        try
        {
            store.Changed += (_, _) => store.Current.Apply(themes, () => true);
            window.Show();
            window.OpenPathAsync("sample.log").GetAwaiter().GetResult();
            var document = Assert.IsType<Cinder.App.Features.LogViewer.LogViewerViewModel>(shell.Document);
            var shortcut = Assert.Single(window.InputBindings.OfType<KeyBinding>(), binding => binding.Key == Key.OemComma);
            Assert.Equal(ModifierKeys.Control, shortcut.Modifiers);
            Assert.Same(shell.PreferencesCommand, shortcut.Command);
            shortcut.Command.Execute(null);
            Assert.True(dialogs.PreferencesShown);

            ThemeHost.Apply(preferences.Resources, AppTheme.Forge);
            preferences.Show();
            preferences.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            var list = preferences.ThemeTiles;
            Assert.Equal(29, list.Items.Count);
            Assert.Equal(3, list.Items.Groups!.Count);
            Assert.Equal(AppTheme.Forge, Assert.IsType<ThemeChoice>(list.SelectedItem).Value);
            var original = window.Background;
            foreach (var choice in ThemeChoice.All)
            {
                list.SelectedItem = choice;
                Assert.Equal(choice.Value, themes.Current);
            }
            Assert.NotSame(original, window.Background);
            Assert.Same(document, shell.Document);
            preferences.FollowWindowsThemeBox.IsChecked = true;
            Assert.False(list.IsEnabled);
            Assert.Null(list.SelectedItem);
            Assert.Equal(AppTheme.Ignition, themes.Current);
            preferences.FollowWindowsThemeBox.IsChecked = false;
            Assert.True(list.IsEnabled);
            Assert.Equal(ThemeChoice.All[^1], list.SelectedItem);
            Assert.Equal(ThemeChoice.All[^1].Value, themes.Current);
            Assert.Empty(errors.Messages);
        }
        finally
        {
            preferences.Close();
            window.Close();
            directory.Delete(recursive: true);
        }
    });
}
