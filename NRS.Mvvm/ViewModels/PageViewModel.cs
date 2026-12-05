using NRS.Mvvm.Interfaces;
using System.Threading.Tasks;

namespace NRS.Mvvm.ViewModels;

public abstract partial class PageViewModel(ISendMessage mainWindow) : SpinningViewModelBase, ISendMessage
{
    protected ISendMessage MainWindow { get; } = mainWindow;

    public virtual Task Initialize() => Task.CompletedTask;

    public virtual Task SendMessage(object parent, string message, object? data = null) => Task.CompletedTask;

    // Hook for pages to block navigation away from themselves (e.g. unsaved edits).
    // Default allows navigation; override to prompt/confirm before returning false.
    public virtual Task<bool> CanNavigateAwayAsync() => Task.FromResult(true);
}
