using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace NRS.Mvvm.Controls.FormControls;

public partial class FormBoolSwitch : TemplatedControl
{
    public static readonly StyledProperty<bool> ValueProperty =
        AvaloniaProperty.Register<FormBoolSwitch, bool>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string> TrueLabelProperty =
    AvaloniaProperty.Register<FormBoolSwitch, string>(nameof(TrueLabel), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<string> FalseLabelProperty =
    AvaloniaProperty.Register<FormBoolSwitch, string>(nameof(FalseLabel), defaultBindingMode: BindingMode.OneWay);

    public bool Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string TrueLabel
    {
        get => GetValue(TrueLabelProperty);
        set => SetValue(TrueLabelProperty, value);
    }

    public string FalseLabel
    {
        get => GetValue(FalseLabelProperty);
        set => SetValue(FalseLabelProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        var btn = e.NameScope.Find<Button>("PART_ControlButton");

        if (btn is not null)
        {
            btn.Click += (s, e) =>
            {
                Value = !Value;
            };
        }


        base.OnApplyTemplate(e);
    }
}