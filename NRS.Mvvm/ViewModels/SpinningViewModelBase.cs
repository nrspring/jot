using CommunityToolkit.Mvvm.ComponentModel;

namespace NRS.Mvvm.ViewModels;

public abstract partial class SpinningViewModelBase : ObservableObject
{
    [ObservableProperty]
    private bool isSpinning;
}
