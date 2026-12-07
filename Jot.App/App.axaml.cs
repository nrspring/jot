using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Notifications;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Jot.App.MainWindow;
using Jot.App.Support.ExtensionMethods;
using Jot.App.Support.Services;
using Jot.Services.Logging;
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

        // The panel view models in Jot.Mvvm report saves and refusals through this.
        collection.AddSingleton<INotificationManager>(new WindowNotificationManager(mainWindow));
        RegisterServices(collection);

        var serviceProvider = collection.BuildServiceProvider();
        WatchForCrashes(serviceProvider.GetRequiredService<IAppLog>());
        var mainViewModel = serviceProvider.GetRequiredService<MainWindowViewModel>();
        mainWindow.DataContext = mainViewModel;

        // Before the window is shown, so it appears where it was left rather than moving there.
        mainWindow.RestorePlacement(serviceProvider.GetRequiredService<ISessionStore>().Load()?.Window);

        base.OnFrameworkInitializationCompleted();

        await mainViewModel.Initialize();
    }

    /// <summary>
    /// Writes anything that escapes to the log, so a crash leaves a trace. Nothing is marked as handled: this only
    /// records, and Jot goes on to do what it would have done anyway.
    /// </summary>
    private static void WatchForCrashes(IAppLog log)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            log.Error(e.IsTerminating ? "Jot crashed: an exception wasn't handled." : "An exception wasn't handled.", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => log.Warning("A background task failed and nothing was watching it: " + e.Exception.GetBaseException().Message);
        Dispatcher.UIThread.UnhandledException += (_, e) => log.Error("An exception wasn't handled on the window's thread.", e.Exception);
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
