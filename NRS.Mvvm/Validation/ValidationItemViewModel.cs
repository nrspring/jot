using CommunityToolkit.Mvvm.ComponentModel;

namespace NRS.Mvvm.Validation;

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
