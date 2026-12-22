using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cinder.App.Features.Preferences;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Tests.Features.Preferences;

public sealed class CustomThemeTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cinder-custom-theme-");

    private SettingsStore OpenStore() =>
        new(Path.Combine(_directory.FullName, "settings.json"));

    public void Dispose() => _directory.Delete(recursive: true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidColorsAreSavedAndRestoredAndTheBuiltInThemeRemainsAvailable(bool dark) => Sta.Run(() =>
    {
        var store = OpenStore();
        var model = new CustomThemeViewModel(store);
        var theme = dark ? AppTheme.Graphite : AppTheme.Champagne;
        model.Starter = model.Starters.Single(choice => choice.Value == theme);
        var expected = CustomThemeColors.Starter(theme);
        if (dark)
        {
            expected = expected with { Canvas = "#181A1F" };
            model.Colors[0].Hex = expected.Canvas;
        }
        Assert.Null(model.Error);
        Assert.NotNull(model.Preview);
        Assert.True(model.ApplyCommand.CanExecute(null));

        model.ApplyCommand.Execute(null);

        var preferences = new PreferencesViewModel(store);
        Assert.True(preferences.CustomActive);
        Assert.Null(preferences.Theme);
        var reopened = OpenStore();
        Assert.True(reopened.Current.UseCustomTheme);
        Assert.Equal(expected, reopened.Current.CustomTheme);
        Assert.Equal(ThemeService.Default, reopened.Current.Theme);
        Assert.Equal(model.Colors.Select(input => input.Hex), new CustomThemeViewModel(reopened).Colors.Select(input => input.Hex));
        preferences.UseBuiltInThemeCommand.Execute(null);
        Assert.False(OpenStore().Current.UseCustomTheme);
        Assert.NotNull(OpenStore().Current.CustomTheme);
    });

    [Fact]
    public void InvalidHexAndLowContrastPreventApplyingTheDraft() => Sta.Run(() =>
    {
        var store = OpenStore();
        var model = new CustomThemeViewModel(store);
        model.Colors[0].Hex = "#000";
        Assert.NotNull(model.Error);
        Assert.Null(model.Preview);
        Assert.False(model.ApplyCommand.CanExecute(null));
        model.ResetColorsCommand.Execute(null);
        model.Colors[1].Hex = model.Colors[0].Hex;
        Assert.NotNull(model.Error);
        Assert.NotNull(model.Preview);
        Assert.False(model.ApplyCommand.CanExecute(null));
        Assert.False(store.Current.UseCustomTheme);
    });

    [Fact]
    public void IndependentSyntaxColorsUndoResetAndRoundTrip() => Sta.Run(() =>
    {
        var store = OpenStore();
        var model = new CustomThemeViewModel(store);
        model.Starter = model.Starters.Single(t => t.Value == AppTheme.Graphite);
        var input = model.SyntaxColors.Single(c => c.Key == "Brush.Syntax.String");
        model.SelectedColor = input;
        var original = CustomThemeColors.Parse(input.Hex);
        var changed = original with { R = (byte)(original.R + 1) };
        model.BeginColorEdit();
        input.Hex = changed.ToString();
        model.EndColorEdit();
        Assert.Equal(changed, model.Preview!.Colour(input.Key));
        Assert.Null(model.Error);
        model.IsComparing = true;
        Assert.Same(model.OriginalPalette, model.ShownPalette);
        model.IsComparing = false;
        model.ApplyCommand.Execute(null);
        var saved = Assert.IsType<CustomThemeColors>(OpenStore().Current.CustomTheme);
        Assert.Equal(changed.ToString(), saved.Syntax!.String);
        Assert.Equal(changed, new CustomThemeViewModel(OpenStore()).Preview!.Colour(input.Key));

        model.ResetSelectedColorCommand.Execute(null);
        Assert.Equal(original, model.Preview!.Colour(input.Key));
        model.UndoCommand.Execute(null);
        Assert.Equal(changed, model.Preview!.Colour(input.Key));
        model.UndoCommand.Execute(null);
        Assert.Equal(original, model.Preview!.Colour(input.Key));
    });

    [Fact]
    public void HsvWheelRoundTripsRgb()
    {
        Assert.Equal(new Rgba(0, 255, 0), ColorWheel.FromHsv(120, 1, 1));
        foreach (var color in new[] { new Rgba(138, 29, 72), Rgba.Black, Rgba.White, new Rgba(80, 120, 240) })
        {
            var (hue, saturation, brightness) = ColorWheel.ToHsv(color);
            Assert.Equal(color, ColorWheel.FromHsv(hue, saturation, brightness));
        }
    }

    [Fact]
    public void VisualEditorSynchronizesInputsAndPreviewAndCancelsTemporaryAppTheme() => Sta.Run(() =>
    {
        var store = OpenStore();
        var model = new CustomThemeViewModel(store);
        var resources = new ResourceDictionary();
        var themes = new ThemeService(resources);
        var before = themes.Current;
        using var errors = new BindingErrors();
        var dialog = new CustomThemeDialog(model, themes) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(dialog.Resources, AppTheme.Merlot);
        dialog.Show();
        try
        {
            dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            var roles = (ListBox)dialog.FindName("RolesList");
            Assert.Equal(21, roles.Items.Count);
            Assert.Equal(Visibility.Visible, dialog.LogPreviewFrame.Visibility);
            var appFrame = (FrameworkElement)dialog.FindName("AppPreviewFrame");
            appFrame.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseDownEvent });
            Assert.Equal("Brush.Surface.Window", model.SelectedColor!.Key);
            dialog.SampleKeyword.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseDownEvent });
            Assert.Equal("Brush.Syntax.Keyword", model.SelectedColor!.Key);

            model.SelectRole("Brush.Accent");
            var wheel = (ColorWheel)dialog.FindName("Wheel");
            var hueSlider = (Slider)dialog.FindName("HueSlider");
            hueSlider.Value = 120;
            Assert.Equal(120, wheel.Hue);
            Assert.Equal(hueSlider.Value, ((Track)hueSlider.Template.FindName("PART_Track", hueSlider)).Value);
            var oldHex = model.SelectedColor!.Hex;
            wheel.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(wheel)!, 0, Key.Right)
            { RoutedEvent = Keyboard.KeyDownEvent });
            Assert.NotEqual(oldHex, model.SelectedColor.Hex);
            model.Starter = model.Starters.Single(t => t.Value == AppTheme.Graphite);
            model.SelectRole("Brush.Syntax.String");
            var hex = (TextBox)dialog.FindName("HexBox");
            var original = CustomThemeColors.Parse(model.SelectedColor!.Hex);
            var changed = original with { R = (byte)(original.R + 1) };
            hex.Text = changed.ToString();
            Assert.Equal(changed.ToString(), model.SelectedColor.Hex);
            Assert.Equal(Color.FromRgb(changed.R, changed.G, changed.B), ((SolidColorBrush)dialog.SampleString.Foreground).Color);
            Assert.Equal(changed.R.ToString(), ((TextBox)dialog.FindName("RedBox")).Text);

            var showApp = (CheckBox)dialog.FindName("PreviewOnApp");
            showApp.IsChecked = true;
            Assert.Equal(changed.ToString(), themes.CurrentCustom!.Syntax!.String);
            Assert.False(store.Current.UseCustomTheme);
            showApp.IsChecked = false;
            Assert.Null(themes.CurrentCustom);

            ((RadioButton)dialog.FindName("LogMode")).IsChecked = true;
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)dialog.FindName("AppPreviewFrame")).Visibility);
            ((RadioButton)dialog.FindName("BothMode")).IsChecked = true;
            Assert.Equal(Visibility.Visible, ((FrameworkElement)dialog.FindName("AppPreviewFrame")).Visibility);

            var red = (TextBox)dialog.FindName("RedBox");
            red.Text = "300";
            Assert.False(((Button)dialog.FindName("ApplyButton")).IsEnabled);
            red.Text = changed.R.ToString();
            Assert.True(((Button)dialog.FindName("ApplyButton")).IsEnabled);
            hex.Text = "#123";
            Assert.False(model.ApplyCommand.CanExecute(null));
            Assert.Equal(Color.FromRgb(changed.R, changed.G, changed.B), ((SolidColorBrush)dialog.SampleString.Foreground).Color);
            hex.Text = changed.ToString();
            showApp.IsChecked = true;
            Assert.NotNull(themes.CurrentCustom);
            Assert.Empty(errors.Messages);
        }
        finally { dialog.Close(); }
        Assert.Equal(before, themes.Current);
        Assert.Null(themes.CurrentCustom);
        Assert.False(store.Current.UseCustomTheme);
    });

    [Fact]
    public void ActivityGradientPreviewsAppliesPersistsAndResets() => Sta.Run(() =>
    {
        var store = OpenStore();
        var model = new CustomThemeViewModel(store);
        model.Starter = model.Starters.Single(t => t.Value == AppTheme.Forge);

        var resources = new ResourceDictionary();
        var themes = new ThemeService(resources);
        using var errors = new BindingErrors();
        var dialog = new CustomThemeDialog(model, themes) { ShowActivated = false, Left = -10000, Top = -10000 };
        ThemeHost.Apply(dialog.Resources, AppTheme.Forge);
        dialog.Show();

        try
        {
            dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            model.SelectRole("Brush.Flame");
            Assert.Equal("Brush.Flame", model.SelectedColor!.Key);

            // Editing Brush.Flame updates preview Brush.Flame and live app Brush.Flame.
            var customFlame = "#33AAFF";
            model.SelectedColor.Hex = customFlame;
            var previewBrush = Assert.IsType<LinearGradientBrush>(dialog.PreviewActivity.Background);
            Assert.Equal(Color.FromRgb(0x33, 0xAA, 0xFF), previewBrush.GradientStops[1].Color);

            var showApp = (CheckBox)dialog.FindName("PreviewOnApp");
            showApp.IsChecked = true;
            var appBrush = Assert.IsType<LinearGradientBrush>(resources["Brush.Flame"]);
            Assert.Equal(Color.FromRgb(0x33, 0xAA, 0xFF), appBrush.GradientStops[1].Color);
            showApp.IsChecked = false;

            // Apply persists Flame and reloads it cleanly.
            model.ApplyCommand.Execute(null);
            var saved = Assert.IsType<CustomThemeColors>(OpenStore().Current.CustomTheme);
            Assert.Equal(customFlame, saved.Flame);

            var reloaded = new CustomThemeViewModel(OpenStore());
            Assert.Equal(customFlame, reloaded.Colors.Single(c => c.Key == "Brush.Flame").Hex);

            // Resetting Brush.Flame restores Forge's flame color (#F7531E).
            reloaded.SelectRole("Brush.Flame");
            reloaded.ResetSelectedColorCommand.Execute(null);
            Assert.Null(reloaded.ValidDraft!.Flame);
            Assert.Equal("#F7531E", reloaded.Colors.Single(c => c.Key == "Brush.Flame").Hex);
        }
        finally
        {
            dialog.Close();
        }
    });

    [Fact]
    public void LogHighlightsAreValidatedPersistedAndUndoAsOneDrag() => Sta.Run(() =>
    {
        var store = OpenStore();
        var model = new CustomThemeViewModel(store);
        model.SelectRole("Brush.Status.Info");
        var before = model.SelectedColor!.Hex;
        model.BeginColorEdit();
        model.SelectedColor.Hex = model.Colors[1].Hex;
        Assert.False(model.ApplyCommand.CanExecute(null));
        Assert.True(model.HasLogIssue);
        var color = CustomThemeColors.Parse(before);
        var changed = (color with { R = (byte)(color.R ^ 1) }).ToString();
        model.SelectedColor.Hex = changed;
        model.EndColorEdit();
        Assert.Null(model.Error);
        model.ApplyCommand.Execute(null);
        Assert.Equal(changed, OpenStore().Current.CustomTheme!.Status!.Info);
        model.UndoCommand.Execute(null);
        Assert.Equal(before, model.SelectedColor!.Hex);
        Assert.False(model.UndoCommand.CanExecute(null));
        model.SelectedColor.Hex = changed;
        model.ResetSelectedColorCommand.Execute(null);
        Assert.Equal(before, model.SelectedColor.Hex);
        Assert.Null(model.ValidDraft!.Status);
    });

    [Fact]
    public void SaveFailureKeepsEditorOpenAndLeavesSavedThemeIntact() => Sta.Run(() =>
    {
        var store = new SettingsStore(_directory.FullName);
        var model = new CustomThemeViewModel(store);
        var applied = false;
        model.Applied += (_, _) => applied = true;
        model.ApplyCommand.Execute(null);
        Assert.False(applied);
        Assert.NotEmpty(model.SaveError!);
        Assert.False(store.Current.UseCustomTheme);
    });
}
