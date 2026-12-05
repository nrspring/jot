using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Data;

namespace NRS.Mvvm.Controls.FormControls;

/// <summary>
/// A Markdown-aware text field: a plain multi-line TextBox while <see cref="IsEditing"/> is set,
/// and the rendered Markdown otherwise. Pairs with <see cref="Controls.MarkdownPresenter"/>,
/// which does the rendering.
/// </summary>
public class FormMarkdownBox : TemplatedControl
{
    public static readonly StyledProperty<string> ValueProperty =
        AvaloniaProperty.Register<FormMarkdownBox, string>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string> ErrorMessageProperty =
        AvaloniaProperty.Register<FormMarkdownBox, string>(nameof(ErrorMessage), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FormMarkdownBox, string>(nameof(Label), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<string> WatermarkProperty =
        AvaloniaProperty.Register<FormMarkdownBox, string>(nameof(Watermark), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<bool> IsEditingProperty =
        AvaloniaProperty.Register<FormMarkdownBox, bool>(nameof(IsEditing), defaultBindingMode: BindingMode.TwoWay);

    public string Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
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

    /// <summary>Whether the raw Markdown is being edited rather than rendered.</summary>
    public bool IsEditing
    {
        get => GetValue(IsEditingProperty);
        set => SetValue(IsEditingProperty, value);
    }
}
