using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// A checklist of a note as rows to tick and type in, to add, reorder and nest items without typing dashes and boxes. Like
/// <see cref="TableEditorView"/> it works on what it is given and says when that has changed; putting it in the note is the
/// work of whoever opened it. It is a box over the note while the note's text is being edited, and in the formatted view it
/// stands in the note where the list is (<see cref="ShowInline"/>).
/// </summary>
public partial class ChecklistEditorView : UserControl
{
    private const double LevelWidth = 26;

    private MarkdownChecklist? _list;
    private readonly List<TextBox> _boxes = [];

    /// <summary>The item last in use, which the buttons over the list act on.</summary>
    private int _item;

    /// <summary>The item being typed in. All of that typing is undone in one step.</summary>
    private int? _typing;

    private readonly Stack<(MarkdownChecklist List, int Item)> _undo = new();
    private readonly Stack<(MarkdownChecklist List, int Item)> _redo = new();
    private string _asOpened = string.Empty;
    private bool _confirmingCancel;

    [GeneratedRegex(@"^\s*(?:(?:[-*+]|\d+[.)])[ \t]+)?(?:\[(?<box>[ xX])\][ \t]*)?")]
    private static partial Regex PastedMark();

    public ChecklistEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);

        AddButton.Click += (_, _) => Add();
        UpButton.Click += (_, _) => MoveUp();
        DownButton.Click += (_, _) => MoveDown();
        OutdentButton.Click += (_, _) => Outdent();
        IndentButton.Click += (_, _) => Indent();
        DeleteButton.Click += (_, _) => Delete(_item);
        LinkButton.Click += (_, _) => _ = AddLinkAsync();
        UndoButton.Click += (_, _) => Step(_undo, _redo);
        RedoButton.Click += (_, _) => Step(_redo, _undo);
        CancelButton.Click += (_, _) => Cancel();
        DoneButton.Click += (_, _) => Close(keep: true);
    }

    /// <summary>Where links come from. Without it there are none.</summary>
    public ICellInserts? Inserts { get; set; }

    /// <summary>The list was changed.</summary>
    public event Action<MarkdownChecklist>? Changed;

    /// <summary>The editor was closed with Done (true) or Cancel (false).</summary>
    public event Action<bool>? Closed;

    public bool IsOpen => _list is not null;

    private bool _inline;

    /// <summary>The note the list is from, when whoever opened it said.</summary>
    public string? Document { get; private set; }

    /// <summary>Draws the lines under an item. Without it only how many there are is said.</summary>
    public Func<string, Control?>? NotesView { get; set; }

    /// <summary>
    /// Makes this part of the page rather than a box over it: nothing to close, no scrolling of its own, and the buttons
    /// under the list, there only while it is being worked in.
    /// </summary>
    public void ShowInline()
    {
        _inline = true;
        Scrim.Classes.Clear();
        Scrim.Padding = default;
        Card.Classes.Clear();
        Closing.IsVisible = Hint.IsVisible = Toolbar.IsVisible = false;
        Scroller.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
        Items.Margin = new Thickness(0, 2);
        Grid.SetRow(Toolbar, 2);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty)
                Toolbar.IsVisible = IsKeyboardFocusWithin;
        };
    }

    /// <summary>Whether this is already showing that list of that note.</summary>
    public bool Shows(string? document, MarkdownChecklist list) => _list is not null && Document == document && AsRead(_list) == Written(list);

    /// <summary>
    /// The list as it comes back from the note. Spaces at the ends of an item aren't kept there, and one just typed must not
    /// look like a change made elsewhere: the list would be built again, taking the cursor out of the item.
    /// </summary>
    private static string AsRead(MarkdownChecklist list) => Written(MarkdownChecklist.Find(list.Write(), 0)!.List);

    public void Open(MarkdownChecklist list, int item, string? document = null)
    {
        Document = document;
        _list = list.Clone();
        _asOpened = Written(_list);
        _undo.Clear();
        _redo.Clear();
        _typing = null;
        _item = Math.Clamp(item, 0, _list.Count - 1);
        IsVisible = true;
        Build();
        UpdateButtons();

        // In the page the cursor stays where it is until an item is clicked.
        if (_inline)
            return;

        // Posted, because the boxes only take the cursor once they have been shown.
        Dispatcher.UIThread.Post(() => Go(_item, int.MaxValue), DispatcherPriority.Input);
    }

    /// <summary>Takes the editor away without saying anything, because what it was changing has gone.</summary>
    public void Dismiss()
    {
        _list = null;
        IsVisible = false;
        _boxes.Clear();
        Items.Children.Clear();
        _undo.Clear();
        _redo.Clear();
    }

    private void Close(bool keep)
    {
        if (_list is null)
            return;

        Dismiss();
        Closed?.Invoke(keep);
    }

    /// <summary>Throwing changes away takes a second press.</summary>
    private void Cancel()
    {
        if (_list is null)
            return;

        if (_confirmingCancel || Written(_list) == _asOpened)
        {
            Close(keep: false);
            return;
        }

        _confirmingCancel = true;
        CancelButton.Content = "Discard changes?";
        CancelButton.Foreground = this.TryFindResource("NegativeBrush", ActualThemeVariant, out var brush) ? brush as IBrush : Brushes.IndianRed;
    }

    private static string Written(MarkdownChecklist list) => string.Join('\n', list.Write());

    /// <summary>The items as they read, for selecting and copying with the text around them.</summary>
    public string AsText => _list is null
        ? string.Empty
        : string.Join('\n', Enumerable.Range(0, _list.Count).Select(i => (_list.IsDone(i) ? "▣ " : "□ ") + _list.Text(i)));

    // ----- Changes. -----

    /// <summary>Makes a change to the shape of the list, which gives the item the cursor should then be in.</summary>
    private void Change(Func<MarkdownChecklist, int> change, int? caret = null)
    {
        if (_list is null)
            return;

        var before = _list.Clone();
        var at = change(_list);
        _typing = null;
        if (Written(before) != Written(_list) || before.Count != _list.Count)
        {
            _undo.Push((before, _item));
            _redo.Clear();
            Build();
            Announce();
        }

        Go(at, caret ?? _boxes[Math.Clamp(at, 0, _boxes.Count - 1)].CaretIndex);
    }

    private void Step(Stack<(MarkdownChecklist List, int Item)> from, Stack<(MarkdownChecklist List, int Item)> to)
    {
        if (_list is null || !from.TryPop(out var state))
            return;

        to.Push((_list, _item));
        _list = state.List;
        _typing = null;
        Build();
        Announce();
        Go(state.Item, int.MaxValue);
    }

    private void Announce()
    {
        UpdateButtons();
        Changed?.Invoke(_list!);
    }

    private void UpdateButtons()
    {
        UndoButton.IsEnabled = _undo.Count > 0;
        RedoButton.IsEnabled = _redo.Count > 0;
        LinkButton.IsVisible = Inserts is not null;
        _confirmingCancel = false;
        CancelButton.Content = "Cancel";
        CancelButton.ClearValue(ForegroundProperty);
        UpdateMoveButtons();
    }

    private void UpdateMoveButtons()
    {
        if (_list is null)
            return;

        var item = Math.Clamp(_item, 0, _list.Count - 1);
        UpButton.IsEnabled = _list.CanMoveUp(item);
        DownButton.IsEnabled = _list.CanMoveDown(item);
        OutdentButton.IsEnabled = _list.CanOutdent(item);
        IndentButton.IsEnabled = _list.CanIndent(item);
        DeleteButton.IsEnabled = _list.Count > 1;
    }

    private void Add() => Change(l => l.AddAfter(_item), 0);

    private void MoveUp() => Change(l => l.MoveUp(_item));

    private void MoveDown() => Change(l => l.MoveDown(_item));

    private void Indent() => Change(l =>
    {
        l.Indent(_item);
        return _item;
    });

    private void Outdent() => Change(l =>
    {
        l.Outdent(_item);
        return _item;
    });

    private void Delete(int item) => Change(l =>
    {
        l.Delete(item);
        return Math.Min(item, l.Count - 1);
    }, int.MaxValue);

    // ----- The rows. -----

    private void Build()
    {
        var list = _list!;
        _boxes.Clear();
        Items.Children.Clear();
        for (var i = 0; i < list.Count; i++)
            Items.Children.Add(Row(list, i));
    }

    private Control Row(MarkdownChecklist list, int index)
    {
        var tick = new CheckBox { IsChecked = list.IsDone(index), Focusable = false, MinWidth = 0, VerticalAlignment = VerticalAlignment.Top };
        var box = new TextBox { Text = list.Text(index), IsUndoEnabled = false, Classes = { "item" }, Tag = index };
        box.Classes.Set("done", list.IsDone(index));

        tick.IsCheckedChanged += (_, _) =>
        {
            if (_list is null || index >= _boxes.Count || _boxes[index] != box || _list.IsDone(index) == (tick.IsChecked == true))
                return;

            _undo.Push((_list.Clone(), index));
            _redo.Clear();
            _typing = null;
            _list.SetDone(index, tick.IsChecked == true);
            box.Classes.Set("done", tick.IsChecked == true);
            Announce();
        };
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                OnTyped(box, index);
        };
        box.GotFocus += (_, _) =>
        {
            _item = index;
            UpdateMoveButtons();
        };
        box.LostFocus += (_, _) => _typing = null;
        box.PastingFromClipboard += (_, e) =>
        {
            e.Handled = true;
            _ = PasteAsync(box, index);
        };
        _boxes.Add(box);

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6, Margin = new Thickness(list.Level(index) * LevelWidth, 0, 0, 0) };
        Grid.SetColumn(box, 1);
        row.Children.Add(tick);
        row.Children.Add(box);

        var notes = list.NoteCount(index);
        if (notes > 0 && NotesView?.Invoke(list.Notes(index)) is { } drawn)
        {
            row.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetRow(drawn, 1);
            Grid.SetColumn(drawn, 1);
            row.Children.Add(drawn);
        }
        else if (notes > 0)
        {
            row.RowDefinitions = new RowDefinitions("Auto,Auto");
            var more = new TextBlock { Text = $"+ {notes} more line{(notes == 1 ? "" : "s")} under this item, kept with it", Classes = { "Caption" }, FontSize = 11 };
            Grid.SetRow(more, 1);
            Grid.SetColumn(more, 1);
            row.Children.Add(more);
        }

        return row;
    }

    private void OnTyped(TextBox box, int index)
    {
        // Not a box of a list that has since been built again.
        if (_list is null || index >= _boxes.Count || _boxes[index] != box || (box.Text ?? string.Empty) == _list.Text(index))
            return;

        if (_typing != index)
        {
            _undo.Push((_list.Clone(), index));
            _redo.Clear();
            _typing = index;
        }

        _list.SetText(index, box.Text ?? string.Empty);
        Announce();
    }

    private void Go(int item, int caret)
    {
        if (_list is null || _boxes.Count == 0)
            return;

        _item = Math.Clamp(item, 0, _boxes.Count - 1);
        var box = _boxes[_item];
        box.Focus(NavigationMethod.Tab);
        box.CaretIndex = Math.Clamp(caret, 0, box.Text?.Length ?? 0);
        box.ClearSelection();
        UpdateMoveButtons();
        Dispatcher.UIThread.Post(() => box.BringIntoView(), DispatcherPriority.Background);
    }

    // ----- Keys, links and pasting. -----

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_list is null)
            return;

        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (command && e.Key == Key.Z && !shift)
            Step(_undo, _redo);
        else if (command && (e.Key == Key.Y || (e.Key == Key.Z && shift)))
            Step(_redo, _undo);
        else if (command && e.Key == Key.K)
            _ = AddLinkAsync();
        else if (command && e.Key == Key.Enter && !_inline)
            Close(keep: true);
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && !_inline)
            Cancel();
        else if (e.Source is not TextBox { Tag: int item } box || !OnItemKey(e, box, item))
            return;

        e.Handled = true;
    }

    private bool OnItemKey(KeyEventArgs e, TextBox box, int item)
    {
        _item = item;
        var plain = e.KeyModifiers == KeyModifiers.None;
        var length = box.Text?.Length ?? 0;
        var noSelection = box.SelectionStart == box.SelectionEnd;

        switch (e.Key)
        {
            // As Tab past the last cell of a table adds a row.
            case Key.Tab when plain:
                Add();
                return true;

            case Key.Tab when e.KeyModifiers == KeyModifiers.Shift:
                Outdent();
                return true;

            case Key.Right when e.KeyModifiers == KeyModifiers.Alt:
                Indent();
                return true;

            case Key.Left when e.KeyModifiers == KeyModifiers.Alt:
                Outdent();
                return true;

            case Key.Up when e.KeyModifiers == KeyModifiers.Alt:
                MoveUp();
                return true;

            case Key.Down when e.KeyModifiers == KeyModifiers.Alt:
                MoveDown();
                return true;

            case Key.Space when e.KeyModifiers == KeyModifiers.Control:
                if (box.Parent is Grid row && row.Children.OfType<CheckBox>().FirstOrDefault() is { } tick)
                    tick.IsChecked = tick.IsChecked != true;

                return true;

            // On an empty item that is under another, Enter moves it out first, as it does in the note.
            case Key.Enter when plain:
                if (length == 0 && _list!.CanOutdent(item))
                    Outdent();
                else
                    SplitItem(box, item);

                return true;

            case Key.Up when plain && item > 0:
                Go(item - 1, box.CaretIndex);
                return true;

            case Key.Down when plain && item + 1 < _boxes.Count:
                Go(item + 1, box.CaretIndex);
                return true;

            case Key.Left when plain && noSelection && box.CaretIndex == 0 && item > 0:
                Go(item - 1, int.MaxValue);
                return true;

            case Key.Right when plain && noSelection && box.CaretIndex == length && item + 1 < _boxes.Count:
                Go(item + 1, 0);
                return true;

            default:
                return false;
        }
    }

    /// <summary>A new item takes what is after the cursor. With the cursor at the start, the new one goes above.</summary>
    private void SplitItem(TextBox box, int item)
    {
        var text = box.Text ?? string.Empty;
        var at = Math.Clamp(box.CaretIndex, 0, text.Length);
        if (at == 0 && text.Length > 0)
        {
            // An item added after and moved up, so that what is under this one stays with it.
            Change(l =>
            {
                var added = l.AddAfter(item);
                l.SetText(added, text);
                l.SetDone(added, l.IsDone(item));
                l.SetText(item, string.Empty);
                l.SetDone(item, false);
                return added;
            }, 0);
            return;
        }

        Change(l =>
        {
            l.SetText(item, text[..at].TrimEnd());
            return l.AddAfter(item, text[at..].TrimStart());
        }, 0);
    }

    private async Task AddLinkAsync()
    {
        if (Inserts is null || _list is null || _item >= _boxes.Count)
            return;

        var item = _item;
        var box = _boxes[item];
        var text = box.Text ?? string.Empty;
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, text.Length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, text.Length);
        var selected = text[start..end];

        // What is already a link isn't turned into the words of another: the new one goes after it.
        if (selected.Contains('['))
        {
            start = end;
            selected = string.Empty;
        }

        var link = await Inserts.ChooseLink(selected);
        if (_list is null || item >= _boxes.Count || _boxes[item] != box)
            return;

        Go(item, end);
        if (link is null)
            return;

        _typing = null;
        box.Text = text[..start] + link + text[end..];
        _typing = null;
        box.CaretIndex = start + link.Length;
    }

    /// <summary>One line goes in the box; several make an item of each, without the list marks they came with.</summary>
    private async Task PasteAsync(TextBox box, int item)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        var text = await clipboard.TryGetTextAsync();
        if (string.IsNullOrEmpty(text) || _list is null || item >= _boxes.Count || _boxes[item] != box)
            return;

        var lines = text.ReplaceLineEndings("\n").Split('\n').Where(x => x.Trim().Length > 0).ToList();
        if (lines.Count < 2)
        {
            box.SelectedText = lines.FirstOrDefault() ?? string.Empty;
            return;
        }

        Change(l =>
        {
            var at = item;
            var fill = l.Text(item).Length == 0;
            foreach (var line in lines)
            {
                var mark = PastedMark().Match(line);
                if (!fill)
                    at = l.AddAfter(at);

                fill = false;
                l.SetText(at, line[mark.Length..].TrimEnd());
                l.SetDone(at, mark.Groups["box"].Success && mark.Groups["box"].Value != " ");
            }

            return at;
        }, int.MaxValue);
    }
}
