using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace NRS.Mvvm.Controls;

public partial class ReadOnlyBoolControl : TemplatedControl
{
    public static readonly StyledProperty<bool> ValueProperty =
        AvaloniaProperty.Register<ReadOnlyBoolControl, bool>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public bool Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }
}