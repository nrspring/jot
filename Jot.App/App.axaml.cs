using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Notifications;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Jot.App.MainWindow;
using Jot.App.Support.ExtensionMethods;
using Jot.Services.Support.ExtensionMethods;

namespace Jot.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override async void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;

        var collection = new ServiceCollection();
        var mainWindow = new MainWindow.MainWindow();
        desktop.MainWindow = mainWindow;

        // The panel view models in NRS.Mvvm report saves and refusals through this.
        collection.AddSingleton<INotificationManager>(new WindowNotificationManager(mainWindow));
        RegisterServices(collection);

        var serviceProvider = collection.BuildServiceProvider();
        var mainViewModel = serviceProvider.GetRequiredService<MainWindowViewModel>();
        mainWindow.DataContext = mainViewModel;

        base.OnFrameworkInitializationCompleted();

        await mainViewModel.Initialize();
    }

    private void RegisterServices(IServiceCollection services)
    {
        AddViewModels(services);
        services.RegisterAppDependencies();
        services.RegisterServicesDependencies();
    }

    private static void AddViewModels(IServiceCollection services) =>
        services.AddSingleton<MainWindowViewModel>();
}
