using CommunityToolkit.Mvvm.ComponentModel;

namespace Jot.Mvvm.ViewModels;

public abstract partial class SpinningViewModelBase : ObservableObject
{
    [ObservableProperty]
    private bool isSpinning;
}
