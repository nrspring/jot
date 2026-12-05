using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using System.Windows.Input;

namespace NRS.Mvvm.Controls.FormControls;

public partial class ConfirmDeleteButton : TemplatedControl
{
    public static readonly StyledProperty<ICommand> CommandProperty =
        AvaloniaProperty.Register<ConfirmDeleteButton, ICommand>(nameof(Command), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<object> CommandParameterProperty =
        AvaloniaProperty.Register<ConfirmDeleteButton, object>(nameof(CommandParameter), defaultBindingMode: BindingMode.OneWay);

    public static readonly StyledProperty<bool> IsInConfirmModeProperty =
        AvaloniaProperty.Register<ConfirmDeleteButton, bool>(nameof(IsInConfirmMode), defaultValue: false, defaultBindingMode: BindingMode.TwoWay);

    public ICommand Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public bool IsInConfirmMode
    {
        get => GetValue(IsInConfirmModeProperty);
        set => SetValue(IsInConfirmModeProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        var deleteButton = e.NameScope.Find<Button>("PART_DeleteButton");
        var confirmButton = e.NameScope.Find<Button>("PART_ConfirmButton");
        var cancelButton = e.NameScope.Find<Button>("PART_CancelButton");

        if (deleteButton is not null)
        {
            deleteButton.Click += OnDeleteButtonClick;
        }

        if (confirmButton is not null)
        {
            confirmButton.Click += OnConfirmButtonClick;
        }

        if (cancelButton is not null)
        {
            cancelButton.Click += OnCancelButtonClick;
        }

        base.OnApplyTemplate(e);
    }

    private void OnDeleteButtonClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        IsInConfirmMode = true;
    }

    private void OnConfirmButtonClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Command?.CanExecute(CommandParameter) == true)
        {
            Command.Execute(CommandParameter);
        }
        IsInConfirmMode = false;
    }

    private void OnCancelButtonClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        IsInConfirmMode = false;
    }
}