using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using NRS.Mvvm.Controls.FormControls;
using NRS.Mvvm.ViewModels;
using System.Collections.ObjectModel;
using System.Windows.Input;


namespace NRS.Mvvm.Controls;

public partial class SimpleListWithAction : TemplatedControl
{
    public static readonly StyledProperty<ICommand> ButtonActionProperty =
            AvaloniaProperty.Register<SimpleListWithAction, ICommand>(nameof(ButtonAction), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<ObservableCollection<ObservableIntStringKeyValuePair>> CatalogProperty =
             AvaloniaProperty.Register<SimpleListWithAction, ObservableCollection<ObservableIntStringKeyValuePair>>(nameof(Catalog), defaultBindingMode: BindingMode.OneWay);

    public ObservableCollection<ObservableIntStringKeyValuePair> Catalog
    {
        get => GetValue(CatalogProperty);
        set => SetValue(CatalogProperty, value);
    }

    public ICommand ButtonAction
    {
        get => GetValue(ButtonActionProperty);
        set => SetValue(ButtonActionProperty, value);
    }
}