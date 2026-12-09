using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>The box that asks which note or file of the project to go to (Ctrl+P), over the page.</summary>
public partial class QuickOpenView : UserControl
{
    /// <summary>The most files listed at once. Typing narrows the list down.</summary>
    private const int MostShown = 100;

    private IReadOnlyList<NoteLinks.Target> _files = [];
    private TaskCompletionSource<NoteLinks.Target?>? _answer;

    public QuickOpenView()
    {
        InitializeComponent();
        Matches.ItemTemplate = new FuncDataTemplate<NoteLinks.Target>((file, _) => new StackPanel
        {
            Children =
            {
                new TextBlock { Text = file?.Title, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = file?.RelativePath.Replace('\\', '/'), FontSize = 11, Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis }
            }
        });

        FindBox.TextChanged += (_, _) => Filter();
        Matches.DoubleTapped += (_, _) => Choose();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);

        // A click outside the box, on the dimmed page, closes it.
        PointerPressed += (_, e) =>
        {
            if (e.Source is Control source && !source.GetVisualAncestors().Any(x => x is Border { Classes: var c } && c.Contains("Card")))
                Dismiss();
        };
    }

    /// <summary>Shows the box and gives the file chosen, or null if it was closed without choosing.</summary>
    /// <param name="files">The project's files, which are what can be gone to.</param>
    public Task<NoteLinks.Target?> Ask(IReadOnlyList<NoteLinks.Target> files)
    {
        Dismiss();
        _files = files;
        _answer = new TaskCompletionSource<NoteLinks.Target?>();

        FindBox.Text = string.Empty;
        Filter();
        IsVisible = true;

        // Posted, because the box only takes the cursor once it has been shown.
        Dispatcher.UIThread.Post(() => FindBox.Focus(), DispatcherPriority.Input);
        return _answer.Task;
    }

    /// <summary>Closes the box with nothing chosen.</summary>
    public void Dismiss() => Finish(null);

    private void Finish(NoteLinks.Target? choice)
    {
        var answer = _answer;
        _answer = null;
        IsVisible = false;
        answer?.TrySetResult(choice);
    }

    /// <summary>Lists what has every word typed in its title or where it is. Titles that start with the words come first.</summary>
    private void Filter()
    {
        var words = (FindBox.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = _files
            .Where(x => words.All(w => x.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                                       || x.RelativePath.Replace('\\', '/').Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(x => words.Length > 0 && x.Title.StartsWith(words[0], StringComparison.CurrentCultureIgnoreCase))
            .Take(MostShown)
            .ToList();

        Matches.ItemsSource = found;
        Matches.IsVisible = found.Count > 0;
        Matches.SelectedIndex = found.Count > 0 ? 0 : -1;
        Hint.Text = found.Count == 0 ? "No note or file here has that name." : null;
        Hint.IsVisible = Hint.Text is not null;
    }

    private void Choose()
    {
        if (Matches.SelectedItem is NoteLinks.Target file)
            Finish(file);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var count = Matches.IsVisible ? Matches.ItemCount : 0;
        switch (e.Key)
        {
            case Key.Escape:
                Dismiss();
                break;

            case Key.Enter:
                Choose();
                break;

            case Key.Down or Key.Up when count > 0:
                Matches.SelectedIndex = Math.Clamp(Matches.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, count - 1);
                Matches.ScrollIntoView(Matches.SelectedIndex);
                break;

            default:
                return;
        }

        e.Handled = true;
    }
}
