using CommunityToolkit.Mvvm.ComponentModel;

namespace Jot.Mvvm.Validation;

public partial class ValidationItemViewModel : ObservableObject
{
    public ValidationItemViewModel(string fieldName, string message)
    {
        FieldName = fieldName;
        Message = message;
    }

    [ObservableProperty]
    private string fieldName;

    [ObservableProperty]
    private string message;
}
