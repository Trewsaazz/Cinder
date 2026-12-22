using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Cinder.App.Resources;
using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Features.Preferences;

public partial class CustomThemeDialog : Window
{
    private readonly CustomThemeViewModel _model;
    private readonly IThemeService _themes;
    private readonly AppTheme _originalTheme;
    private readonly CustomThemeColors? _originalCustom;
    private readonly DispatcherTimer _appPreviewTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private Palette? _renderedPalette;
    private bool _ready;
    private bool _syncing;
    private bool _temporaryTheme;

    internal CustomThemeDialog(CustomThemeViewModel model, IThemeService themes)
    {
        _model = model;
        _themes = themes;
        _originalTheme = themes.Current;
        _originalCustom = themes.CurrentCustom;
        InitializeComponent();
        Width = Math.Min(Width, Math.Max(MinWidth, SystemParameters.WorkArea.Width - 24));
        Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24));
        DataContext = model;
        Wheel.Changed += OnWheelChanged;
        Wheel.EditStarted += (_, _) => model.BeginColorEdit();
        Wheel.EditEnded += (_, _) => model.EndColorEdit();
        foreach (var slider in new[] { HueSlider, SaturationSlider, BrightnessSlider })
        {
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => model.BeginColorEdit()));
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => model.EndColorEdit()));
        }
        _appPreviewTimer.Tick += (_, _) => { _appPreviewTimer.Stop(); PreviewOnApplication(); };
        model.PropertyChanged += OnModelChanged;
        model.Applied += OnApplied;
        _ready = true;
        HueSlider.Background = ColorWheel.Ramp(Enumerable.Range(0, 7).Select(i => ColorWheel.FromHsv(i * 60, 1, 1)).ToArray());
        SyncPicker();
        RefreshPreview();
        OnPreviewModeChanged(this, new RoutedEventArgs());
        Closed += OnClosed;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CustomThemeViewModel.SaveError))
            SaveError.Visibility = _model.SaveError is null ? Visibility.Collapsed : Visibility.Visible;
        if (e.PropertyName == nameof(CustomThemeViewModel.SelectedColor))
        {
            if (_model.SelectedColor is { } selected)
                RolesList.ScrollIntoView(selected);
            SyncPicker();
        }
        if (e.PropertyName is nameof(CustomThemeViewModel.ShownPalette) or nameof(CustomThemeViewModel.Error)
            or nameof(CustomThemeViewModel.HasAppIssue) or nameof(CustomThemeViewModel.HasLogIssue))
        {
            RefreshPreview();
            SyncPicker();
            if (PreviewOnApp.IsChecked == true)
            {
                _appPreviewTimer.Stop();
                _appPreviewTimer.Start();
            }
        }
    }

    private void RefreshPreview()
    {
        if (_model.ShownPalette is { } palette && !ReferenceEquals(palette, _renderedPalette))
        {
            var dictionaries = PreviewScope.Resources.MergedDictionaries;
            var resources = PaletteResources.Create(palette);
            if (dictionaries.Count == 0)
                dictionaries.Add(resources);
            else
                dictionaries[0] = resources;
            _renderedPalette = palette;
        }
        var hasError = _model.Error is not null;
        CheckStatus.Text = hasError ? Strings.CustomTheme_ContrastIssues : Strings.CustomTheme_ContrastPass;
        CheckStatus.SetResourceReference(TextBlock.ForegroundProperty, hasError ? "Brush.Status.Error" : "Brush.Status.Success");
        PaletteError.Visibility = hasError ? Visibility.Visible : Visibility.Collapsed;
        ContrastDetails.Visibility = _model.Issues.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var inputs = _model.AllColors;
        foreach (var border in Descendants<Border>(AppPreviewFrame).Append(AppPreviewFrame))
        {
            if (border.Tag is not string key)
                continue;
            var issue = !_model.IsComparing && inputs.Any(c => c.Key == key && c.HasIssue);
            if (border == AppPreviewFrame)
                issue |= !_model.IsComparing && _model.HasAppIssue;
            if (border.BorderThickness != default)
                border.SetResourceReference(Border.BorderBrushProperty, issue ? "Brush.Status.Error" : "Brush.Border.Default");
        }
        LogPreviewFrame.SetResourceReference(Border.BorderBrushProperty,
            !_model.IsComparing && _model.HasLogIssue ? "Brush.Status.Error" : "Brush.Border.Default");
    }

    private void OnPreviewModeChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
            return;
        var app = LogMode.IsChecked != true;
        var log = AppMode.IsChecked != true;
        AppPreviewFrame.Visibility = app ? Visibility.Visible : Visibility.Collapsed;
        LogPreviewFrame.Visibility = log ? Visibility.Visible : Visibility.Collapsed;
        AppRow.Height = app ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        LogRow.Height = log ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    private void OnSampleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;
        for (var element = e.OriginalSource as DependencyObject; element is not null; element = ParentOf(element))
        {
            if (element is ScrollBar)
                return;
            if (element is FrameworkContentElement { Tag: string role })
            {
                _model.SelectRole(role);
                return;
            }
            if (element is FrameworkElement { Tag: string key })
            {
                e.Handled = true;
                _model.SelectRole(key);
                return;
            }
            if (element == sender)
                break;
        }
    }

    private static DependencyObject? ParentOf(DependencyObject element) => element is Visual or System.Windows.Media.Media3D.Visual3D
        ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;
            foreach (var descendant in Descendants<T>(child))
                yield return descendant;
        }
    }

    private void SyncPicker()
    {
        if (!_ready || _syncing || _model.SelectedColor?.TryColor(out var color) != true)
            return;
        _syncing = true;
        try
        {
            var (hue, saturation, brightness) = ColorWheel.ToHsv(color);
            HueSlider.Value = hue;
            SaturationSlider.Value = saturation;
            BrightnessSlider.Value = brightness;
            Wheel.SetPosition(hue, saturation);
            UpdatePickerRamps();
            SetRgb(color);
        }
        finally { _syncing = false; }
    }

    private void SetRgb(Rgba color)
    {
        RedBox.Text = color.R.ToString(CultureInfo.InvariantCulture);
        GreenBox.Text = color.G.ToString(CultureInfo.InvariantCulture);
        BlueBox.Text = color.B.ToString(CultureInfo.InvariantCulture);
        SetRgbValid(true);
    }

    private void SetRgbValid(bool valid)
    {
        if (valid && RgbError.Visibility == Visibility.Visible && PreviewOnApp.IsChecked == true)
            _appPreviewTimer.Start();
        RgbError.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        ApplyButton.IsEnabled = valid;
        if (!valid)
            RestoreApplication();
    }

    private void OnWheelChanged(object? sender, EventArgs e)
    {
        if (!_ready || _syncing)
            return;
        _syncing = true;
        try
        {
            HueSlider.Value = Wheel.Hue;
            SaturationSlider.Value = Wheel.Saturation;
            UpdatePickerRamps();
            SetPickerColor(ColorWheel.FromHsv(Wheel.Hue, Wheel.Saturation, BrightnessSlider.Value));
        }
        finally { _syncing = false; }
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _syncing)
            return;
        _syncing = true;
        try
        {
            Wheel.SetPosition(HueSlider.Value, SaturationSlider.Value);
            UpdatePickerRamps();
            SetPickerColor(ColorWheel.FromHsv(HueSlider.Value, SaturationSlider.Value, BrightnessSlider.Value));
        }
        finally { _syncing = false; }
    }

    private void SetPickerColor(Rgba color)
    {
        if (_model.SelectedColor is { } input)
            input.Hex = color.ToString();
        SetRgb(color);
    }

    private void UpdatePickerRamps()
    {
        var hue = HueSlider.Value;
        var saturation = SaturationSlider.Value;
        var brightness = BrightnessSlider.Value;
        SaturationSlider.Background = ColorWheel.Ramp(ColorWheel.FromHsv(hue, 0, brightness), ColorWheel.FromHsv(hue, 1, brightness));
        BrightnessSlider.Background = ColorWheel.Ramp(Rgba.Black, ColorWheel.FromHsv(hue, saturation, 1));
    }

    private void OnRgbChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _syncing)
            return;
        if (!byte.TryParse(RedBox.Text, out var r) || !byte.TryParse(GreenBox.Text, out var g) || !byte.TryParse(BlueBox.Text, out var b))
        {
            SetRgbValid(false);
            return;
        }
        if (_model.SelectedColor is { } input)
            input.Hex = new Rgba(r, g, b).ToString();
        SyncPicker();
        SetRgbValid(true);
    }

    private void OnAppPreviewChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
            return;
        _appPreviewTimer.Stop();
        if (PreviewOnApp.IsChecked == true)
            PreviewOnApplication();
        else
            RestoreApplication();
    }

    private void PreviewOnApplication()
    {
        if (PreviewOnApp.IsChecked != true)
            return;
        if (!_model.IsComparing && _model.ValidDraft is { } draft && RgbError.Visibility != Visibility.Visible)
        {
            _themes.Apply(_model.SavedTheme, draft);
            _temporaryTheme = true;
        }
        else
            RestoreApplication();
    }

    private void RestoreApplication()
    {
        if (_temporaryTheme)
            _themes.Apply(_originalTheme, _originalCustom);
        _temporaryTheme = false;
    }

    private void OnApplied(object? sender, EventArgs e)
    {
        _appPreviewTimer.Stop();
        _themes.Apply(_model.SavedTheme, _model.ValidDraft);
        _temporaryTheme = false;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void OnClosed(object? sender, EventArgs e)
    {
        _appPreviewTimer.Stop();
        RestoreApplication();
        _model.PropertyChanged -= OnModelChanged;
        _model.Applied -= OnApplied;
    }
}
