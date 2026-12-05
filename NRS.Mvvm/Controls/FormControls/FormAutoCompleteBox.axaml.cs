using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using System.Collections;

namespace NRS.Mvvm.Controls.FormControls;

public class FormAutoCompleteBox : TemplatedControl
{
    private AutoCompleteBox? autoCompleteBox;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        autoCompleteBox = e.NameScope.Find<AutoCompleteBox>("PART_AutoCompleteBox");

        if (e.NameScope.Find<Button>("PART_DropDownToggle") is { } toggle)
            toggle.Click += OnDropDownToggleClick;
    }

    // Flips the inner AutoCompleteBox's own dropdown state rather than opening a second popup,
    // so the two stay in sync regardless of which one the user interacts with next. Deliberately
    // does not call Focus(): AutoCompleteBox opens and populates correctly from IsDropDownOpen
    // alone, and forcing focus (in either order relative to the toggle) was confirmed with a
    // headless test to make the popup close again within the same click — open, then immediately
    // closed, or on the second click, unable to close at all.
    private void OnDropDownToggleClick(object? sender, RoutedEventArgs e)
    {
        if (autoCompleteBox is null)
            return;

        autoCompleteBox.IsDropDownOpen = !autoCompleteBox.IsDropDownOpen;
    }

    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, string>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IEnumerable> ItemsSourceProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, IEnumerable>(nameof(ItemsSource), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<string> ErrorMessageProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, string>(nameof(ErrorMessage), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, string>(nameof(Label), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<string> WatermarkProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, string>(nameof(Watermark), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<int> MinimumPrefixLengthProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, int>(nameof(MinimumPrefixLength), defaultValue: 1, defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<double> MaxDropDownHeightProperty =
        AvaloniaProperty.Register<FormAutoCompleteBox, double>(nameof(MaxDropDownHeight), defaultValue: 200.0, defaultBindingMode: BindingMode.OneWay);

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IEnumerable ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public string ErrorMessage
    {
        get => GetValue(ErrorMessageProperty);
        set => SetValue(ErrorMessageProperty, value);
    }

    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Watermark
    {
        get => GetValue(WatermarkProperty);
        set => SetValue(WatermarkProperty, value);
    }

    public int MinimumPrefixLength
    {
        get => GetValue(MinimumPrefixLengthProperty);
        set => SetValue(MinimumPrefixLengthProperty, value);
    }

    public double MaxDropDownHeight
    {
        get => GetValue(MaxDropDownHeightProperty);
        set => SetValue(MaxDropDownHeightProperty, value);
    }
}