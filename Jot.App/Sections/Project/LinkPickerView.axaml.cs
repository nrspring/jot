using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>What was chosen for a link: a web or mail address, or else a file of the project.</summary>
public sealed record LinkChoice(string? Address, NoteLinks.Target? File, string Words);

/// <summary>The box that asks where a link should lead, over whatever asked.</summary>
public partial class LinkPickerView : UserControl
{
    /// <summary>The most files listed at once. Typing narrows the list down.</summary>
    private const int MostShown = 200;

    // "example.com/page": an address typed without "https://" in front. Tried only when no file matches.
    [GeneratedRegex(@"^[\w-]+(\.[\w-]+)*\.[a-z]{2,}(/\S*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Domain();

    private IReadOnlyList<NoteLinks.Target> _files = [];
    private TaskCompletionSource<LinkChoice?>? _answer;

    public LinkPickerView()
    {
        InitializeComponent();
        Matches.ItemTemplate = new FuncDataTemplate<NoteLinks.Target>((file, _) => new StackPanel
        {
            Children =
            {
                new TextBlock { Text = file?.Title, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = file?.RelativePath, FontSize = 11, Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis }
            }
        });

        ToBox.TextChanged += (_, _) => Filter();
        Matches.SelectionChanged += (_, _) => UpdateInsert();
        Matches.DoubleTapped += (_, _) => Insert();
        InsertButton.Click += (_, _) => Insert();
        CancelButton.Click += (_, _) => Dismiss();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    /// <summary>Shows the box and gives what was chosen, or null if it was closed without choosing.</summary>
    /// <param name="files">The project's files that can be linked to.</param>
    /// <param name="words">The text the link should show to begin with: what was selected.</param>
    public Task<LinkChoice?> Ask(IReadOnlyList<NoteLinks.Target> files, string words)
    {
        Dismiss();
        _files = files;
        _answer = new TaskCompletionSource<LinkChoice?>();

        // A selected address is where the link should go, not what it should say.
        var isAddress = NoteInserts.IsWebAddress(words);
        ToBox.Text = isAddress ? words.Trim() : string.Empty;
        WordsBox.Text = isAddress ? string.Empty : words;
        Filter();
        IsVisible = true;

        // Posted, because the box only takes the cursor once it has been shown.
        Dispatcher.UIThread.Post(() => ToBox.Focus(), DispatcherPriority.Input);
        return _answer.Task;
    }

    /// <summary>Closes the box with nothing chosen.</summary>
    public void Dismiss() => Finish(null);

    private void Finish(LinkChoice? choice)
    {
        var answer = _answer;
        _answer = null;
        IsVisible = false;
        answer?.TrySetResult(choice);
    }

    private string Typed => ToBox.Text?.Trim() ?? string.Empty;

    private void Filter()
    {
        var typed = Typed;
        var found = NoteInserts.IsWebAddress(typed)
            ? []
            : _files.Where(x => x.Title.Contains(typed, StringComparison.CurrentCultureIgnoreCase)
                                || x.RelativePath.Replace('\\', '/').Contains(typed, StringComparison.CurrentCultureIgnoreCase))
                .Take(MostShown)
                .ToList();

        Matches.ItemsSource = found;
        Matches.IsVisible = found.Count > 0;
        Matches.SelectedIndex = typed.Length > 0 && found.Count > 0 ? 0 : -1;
        UpdateInsert();
    }

    /// <summary>The address the link would go to, or null when it is for a file or there is nothing yet.</summary>
    private string? Address()
    {
        var typed = Typed;
        if (NoteInserts.IsWebAddress(typed))
            return typed;

        return !Matches.IsVisible && Domain().IsMatch(typed) ? "https://" + typed : null;
    }

    private void UpdateInsert()
    {
        var address = Address();
        InsertButton.IsEnabled = address is not null || Matches.SelectedItem is not null;
        Hint.Text = address is not null ? $"Links to {address}" : !Matches.IsVisible ? "No note or file here has that name." : null;
        Hint.IsVisible = Hint.Text is not null;
    }

    private void Insert()
    {
        var words = WordsBox.Text?.Trim() ?? string.Empty;
        if (Address() is { } address)
            Finish(new LinkChoice(address, null, words));
        else if (Matches.SelectedItem is NoteLinks.Target file)
            Finish(new LinkChoice(null, file, words));
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var count = Matches.IsVisible ? Matches.ItemCount : 0;
        switch (e.Key)
        {
            case Key.Escape:
                Dismiss();
                break;

            // Not on Cancel, where Enter means what the button says.
            case Key.Enter when !CancelButton.IsFocused:
                Insert();
                break;

            case Key.Down or Key.Up when ToBox.IsFocused && count > 0:
                Matches.SelectedIndex = Math.Clamp(Matches.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, count - 1);
                Matches.ScrollIntoView(Matches.SelectedIndex);
                break;

            default:
                return;
        }

        e.Handled = true;
    }
}
