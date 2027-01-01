using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.App.MainWindow;
using Jot.App.Sections.Home;
using Jot.App.Sections.Project;
using Jot.App.Support.Services;

namespace Jot.UiTests;

/// <summary>
/// Jot itself, running with no screen on notes and settings of its own, which are taken away again afterwards. It is
/// worked with the mouse and keyboard, as a user would.
/// </summary>
public sealed class AppDriver : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "jot-ui-tests-" + Guid.NewGuid().ToString("N"));

    public AppDriver()
    {
        Notes = Path.Combine(_folder, "notes");
        Directory.CreateDirectory(Notes);
    }

    /// <summary>The notes folder the app is given.</summary>
    public string Notes { get; }

    public MainWindow Window { get; private set; } = null!;

    /// <summary>Writes a file of the notes folder. Do this before <see cref="Start"/>.</summary>
    public void Put(string path, string text)
    {
        var full = Path.Combine(Notes, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    public string Get(string path) => File.ReadAllText(Path.Combine(Notes, path));

    public void Start(int width = 1100, int height = 640)
    {
        var data = Path.Combine(_folder, "data");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "settings.json"), JsonSerializer.Serialize(new { NotesRoot = Notes }));

        // Before the app starts, so nothing of the user's own is read or written.
        Environment.SetEnvironmentVariable(AppConfig.DataLocationVariable, data);

        var lifetime = new ClassicDesktopStyleApplicationLifetime();
        AppBuilder.Configure<Jot.App.App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithLifetime(lifetime);

        // Headless has no native drag source. Use Avalonia's managed one to drive drags with mouse events.
        var dragSourceType = typeof(Window).Assembly.GetType("Avalonia.Platform.InProcessDragSource", throwOnError: true)!;
        var dragSource = (IPlatformDragSource)Activator.CreateInstance(dragSourceType)!;
        var locatorType = typeof(AvaloniaLocator);
        var locator = locatorType.GetProperty("CurrentMutable")!.GetValue(null);
        var bind = locatorType.GetMethod("Bind", 1, System.Type.EmptyTypes)!.MakeGenericMethod(typeof(IPlatformDragSource));
        var registration = bind.Invoke(locator, null)!;
        var toConstant = registration.GetType().GetMethod("ToConstant")!.MakeGenericMethod(dragSourceType);
        toConstant.Invoke(registration, [dragSource]);

        Window = (MainWindow)lifetime.MainWindow!;
        Window.WindowState = WindowState.Normal;
        Window.Width = width;
        Window.Height = height;
        Window.Show();
        Wait(() => Window.DataContext is MainWindowViewModel { CurrentViewModel: ProjectTabsViewModel { Selected: not null } });
    }

    public ProjectTabsViewModel Tabs => (ProjectTabsViewModel)((MainWindowViewModel)Window.DataContext!).CurrentViewModel!;

    /// <summary>The page of the tab being shown, when it is the list of projects.</summary>
    public HomeViewModel Home => (HomeViewModel)Tabs.Selected!.Page;

    /// <summary>The page of the tab being shown, when it is a project.</summary>
    public ProjectViewModel Project => (ProjectViewModel)Tabs.Selected!.Page;

    public string Titles => string.Join(" | ", Tabs.Tabs.Select(x => x.Title));

    /// <summary>Lets the app get on for a while.</summary>
    public void Pump(int milliseconds = 300)
    {
        var watch = Stopwatch.StartNew();
        do
        {
            // Timers only come due while there are jobs to run: something animating used to see to that by accident, and
            // this makes it so. It matters to nothing but this headless loop; a real one is never idle.
            Dispatcher.UIThread.Post(() => { }, DispatcherPriority.Background);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(10);
        } while (watch.ElapsedMilliseconds < milliseconds);
    }

    /// <summary>Lets the app get on until something is so, then a little longer. Gives up after ten seconds.</summary>
    public bool Wait(Func<bool> until)
    {
        var watch = Stopwatch.StartNew();
        while (!until())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10))
                return false;

            Pump(20);
        }

        Pump();
        return true;
    }

    public IEnumerable<T> All<T>() where T : Visual => Window.GetVisualDescendants().OfType<T>();

    public T Named<T>(string name) where T : Control => All<T>().First(x => x.Name == name && x.IsEffectivelyVisible);

    public void Click(Control control, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;
        Window.MouseMove(at);
        Window.MouseDown(at, button, modifiers);
        Window.MouseUp(at, button, modifiers);
        Pump();
    }

    public void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, modifiers);
        Window.KeyReleaseQwerty(key, modifiers);
        Pump();
    }

    public void Type(string text)
    {
        Window.KeyTextInput(text);
        Pump(100);
    }

    /// <summary>Types in the search box and waits for the results.</summary>
    public void Search(string text)
    {
        Press(PhysicalKey.F, RawInputModifiers.Control | RawInputModifiers.Shift);
        Home.SearchText = string.Empty;
        Pump(100);
        Type(text);
        Wait(() => Home.IsSearching && Home.SearchStatus is not ("" or "Searching…"));
    }

    /// <summary>Clicks the result with this title, scrolling to it first: only the rows on screen exist.</summary>
    public void OpenResult(string title)
    {
        var list = Named<ListBox>("ResultList");
        var index = Home.Results.ToList().FindIndex(x => string.Concat(x.Title.Select(r => r.Text)) == title);
        if (index < 0)
            throw new InvalidOperationException($"No result called \"{title}\".");

        list.ScrollIntoView(index);
        Pump();
        Click((Control)list.ContainerFromIndex(index)!);
    }

    /// <summary>Clicks a file or folder in the list on the left.</summary>
    public void ClickInList(string name, MouseButton button = MouseButton.Left)
    {
        var item = All<TreeViewItem>().First(x => x.IsEffectivelyVisible && x.DataContext is FolderNode node && node.Name == name);
        Click(item.GetVisualDescendants().OfType<TextBlock>().First(x => x.Text == name), button);
    }

    /// <summary>What Ctrl+C copies, which is how the selection of a formatted note is seen.</summary>
    public string Copied()
    {
        var clipboard = Window.Clipboard!;

        // The key has to arrive somewhere in the project's page, as it would after any click there.
        All<TreeViewItem>().First(x => x.IsEffectivelyVisible).Focus();
        Done(clipboard.ClearAsync());
        Press(PhysicalKey.C, RawInputModifiers.Control);
        var read = clipboard.TryGetTextAsync();
        Done(read);
        return read.Result ?? string.Empty;
    }

    public void Done(Task task)
    {
        Wait(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left in the temporary folder, which is cleared out in time.
        }
    }
}
