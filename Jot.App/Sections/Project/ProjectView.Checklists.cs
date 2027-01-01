using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Document;
using ColorTextBlock.Avalonia;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Checklists in a note, handled much as tables are: while editing, a button that opens the checklist the cursor is in as rows
/// to tick and type in (<see cref="ChecklistEditorView"/>), or starts one; Enter carries a list on, and Tab / Shift+Tab move an
/// item in and out. In the formatted view each checklist is its own editor, where it stands in the note.
/// </summary>
public partial class ProjectView
{
    private void SetUpChecklists()
    {
        ChecklistButton.Click += (_, _) => OnChecklistButton();
        EditorBox.TextArea.Caret.PositionChanged += (_, _) => UpdateChecklistButton();
        ChecklistEditor.Changed += list => WriteTable(string.Join(Newline(), list.Write()));
        ChecklistEditor.Closed += OnTableEditorClosed;
        ChecklistEditor.Inserts = this;
    }

    private List<string> NoteLines()
    {
        var document = EditorBox.Document;
        return document.Lines.Select(x => document.GetText(x.Offset, x.Length)).ToList();
    }

    /// <summary>The checklist the cursor is in, or null.</summary>
    private ChecklistInNote? ChecklistAtCaret()
    {
        if (_viewModel is not { IsMarkdownDocument: true })
            return null;

        var document = EditorBox.Document;
        var line = document.GetLineByOffset(EditorBox.CaretOffset);

        // A blank line, or one with neither a box nor an indent, isn't in a list: no need to look through the note.
        var text = document.GetText(line.Offset, line.Length);
        if (text.Trim().Length == 0 || !(text.Contains('[') || text[0] is ' ' or '\t' or '>'))
            return null;

        return MarkdownChecklist.Find(NoteLines(), line.LineNumber - 1);
    }

    private void UpdateChecklistButton()
    {
        var inList = ChecklistAtCaret() is not null;
        ChecklistButtonText.Text = inList ? "Edit checklist" : "Checklist";
        ToolTip.SetTip(ChecklistButton, inList ? "Edit this checklist" : "Start a checklist");
    }

    private void OnChecklistButton()
    {
        if (ChecklistAtCaret() is { } found)
        {
            OpenChecklistEditor(found);
            return;
        }

        // Selected lines become the items. Otherwise a new list goes in, as a new table would.
        if (EditorBox.SelectionLength > 0)
            InsertChecklist();
        else
            EditorBox.CaretOffset = PlaceTable(["- [ ] "]) + "- [ ] ".Length;

        if (ChecklistAtCaret() is { } made)
            OpenChecklistEditor(made);
    }

    /// <param name="line">The line of the note whose item to start in. Without it, the one the cursor is in.</param>
    private void OpenChecklistEditor(ChecklistInNote found, int? line = null)
    {
        _previewToReturnTo = null;
        var document = EditorBox.Document;
        var at = line ?? document.GetLineByOffset(EditorBox.CaretOffset).LineNumber - 1;
        var first = document.GetLineByNumber(found.FirstLine + 1);
        var last = document.GetLineByNumber(found.FirstLine + found.LineCount);

        // The same note of where it is as for a table: only one of the two editors is ever open.
        _tableAt = first.Offset;
        _tableAsFound = _tableAsInNote = document.GetText(first.Offset, last.EndOffset - first.Offset);
        _tableUnchanged = string.Join(Newline(), found.List.Write());
        _tableWritten = false;

        ChecklistEditor.Open(found.List, found.List.ItemAtLine(at - found.FirstLine));
    }

    // ----- The lists in the formatted view, each an editor where the list is. -----

    private IEnumerable<ChecklistEditorView> InlineChecklists() => NoteViewer.GetVisualDescendants().OfType<ChecklistEditorView>();

    /// <summary>
    /// Puts an editor where each of the note's checklists was left out of the drawing, and brings those already there up to
    /// the note's text.
    /// </summary>
    private void ShowChecklists()
    {
        if (_viewModel is not { IsRenderedView: true, IsMarkdownDocument: true } viewModel)
            return;

        NoteViewer.UpdateLayout();
        foreach (var block in NoteViewer.GetVisualDescendants().OfType<CTextBlock>().ToList())
        {
            if (block.Text is not { Length: > 0 } text || text.Trim() is not [var mark]
                || mark is < NoteMarkdown.FirstChecklistMark or > NoteMarkdown.LastChecklistMark || block.Parent is not Panel panel)
                continue;

            var editor = new ChecklistEditorView { Tag = mark - NoteMarkdown.FirstChecklistMark, Inserts = this, NotesView = NotesUnderItem };
            editor.ShowInline();
            editor.Changed += list => OnInlineChecklistChanged(editor, list);

            PutInPlaceOf(panel, block, editor);
        }

        var lists = MarkdownChecklist.FindAll(viewModel.DocumentText.ReplaceLineEndings("\n").Split('\n')).ToList();
        foreach (var editor in InlineChecklists().ToList())
        {
            if (editor.Tag is int index && index < lists.Count && !editor.Shows(viewModel.DocumentPath, lists[index].List))
                editor.Open(lists[index].List, 0, viewModel.DocumentPath);
        }
    }

    private static void PutInPlaceOf(Panel panel, Control old, Control with)
    {
        var at = panel.Children.IndexOf(old);
        Grid.SetRow(with, Grid.GetRow(old));
        Grid.SetColumn(with, Grid.GetColumn(old));
        DockPanel.SetDock(with, DockPanel.GetDock(old));
        panel.Children.RemoveAt(at);
        panel.Children.Insert(at, with);
    }

    private void OnInlineChecklistChanged(ChecklistEditorView editor, MarkdownChecklist list)
    {
        if (_viewModel is not { IsRenderedView: true } viewModel || editor.Tag is not int index || editor.Document != viewModel.DocumentPath)
            return;

        var text = viewModel.DocumentText;
        var lines = text.ReplaceLineEndings("\n").Split('\n').ToList();
        if (MarkdownChecklist.FindAll(lines).ElementAtOrDefault(index) is not { } found)
            return;

        lines.RemoveRange(found.FirstLine, found.LineCount);
        lines.InsertRange(found.FirstLine, list.Write());
        viewModel.SetTextFromPreview(string.Join(text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n", lines));
    }

    /// <summary>What is indented under an item, formatted as the rest of the note is.</summary>
    private Control? NotesUnderItem(string markdown)
    {
        if (_viewModel is not { } viewModel)
            return null;

        var view = new Markdown.Avalonia.MarkdownScrollViewer
        {
            AssetPathRoot = viewModel.DocumentFolderPath,
            Markdown = viewModel.ForDisplay(markdown)
        };
        view.Plugins.Plugins.Add(new NoteInlines());
        view.Styles.Add(new StyleInclude(new Uri("avares://Jot.App/")) { Source = new Uri("avares://Jot.App/Sections/Project/NoteMarkdownStyles.axaml") });
        if (view.Engine is Markdown.Avalonia.Markdown engine)
            engine.HyperlinkCommand = viewModel.OpenLinkCommand;

        return view;
    }

    /// <summary>
    /// Enter at the end of, or within, an item starts the next one, and on an empty item ends the list (or moves it out a
    /// level). Tab and Shift+Tab move an item, and what is under it, in and out. Returns true when the key was a checklist's.
    /// </summary>
    private bool OnChecklistKey(KeyEventArgs e)
    {
        var enter = e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None;
        var tab = e.Key == Key.Tab && (e.KeyModifiers & ~KeyModifiers.Shift) == 0;
        if ((!enter && !tab) || _linkList is not null || EditorBox.SelectionLength > 0 || ChecklistAtCaret() is not { } found)
            return false;

        var document = EditorBox.Document;
        var line = document.GetLineByOffset(EditorBox.CaretOffset);
        var source = document.GetText(line.Offset, line.Length);

        // Only on an item's own line: the lines under one are ordinary text, or code.
        var within = line.LineNumber - 1 - found.FirstLine;
        var item = found.List.ItemAtLine(within);
        if (found.List.LineOf(item) != within)
            return false;

        if (tab)
        {
            if (e.KeyModifiers == KeyModifiers.Shift)
                found.List.Outdent(item);
            else
                found.List.Indent(item);

            ReplaceList(found, line);
        }
        else
        {
            var textStart = source.IndexOf(']') + 1;
            var column = EditorBox.CaretOffset - line.Offset;
            if (column < textStart)
                return false;

            if (found.List.Text(item).Length > 0)
            {
                var newline = Newline();
                var mark = source[..source.IndexOf('[')];
                var number = Regex.Match(mark, @"\d+(?=[.)]\s*$)");
                if (number.Success)
                    mark = mark[..number.Index] + (long.Parse(number.Value) + 1) + mark[(number.Index + number.Length)..];

                var added = newline + mark + "[ ] ";
                var rest = source[column..].TrimStart();
                var from = source[..column].TrimEnd().Length;
                from = Math.Max(from, textStart);
                document.Replace(line.Offset + from, line.Length - from, added + rest);
                EditorBox.CaretOffset = line.Offset + from + added.Length;

                // The items after a new numbered one move up a number.
                if (number.Success && ChecklistAtCaret() is { } numbered)
                    ReplaceList(numbered, document.GetLineByOffset(EditorBox.CaretOffset));
            }
            else if (found.List.CanOutdent(item))
            {
                found.List.Outdent(item);
                ReplaceList(found, line);
            }
            else
            {
                // The empty item goes, leaving the cursor on an empty line after the list.
                document.Replace(line.Offset, line.Length, found.List.Prefix);
                EditorBox.CaretOffset = line.Offset + found.List.Prefix.Length;
            }
        }

        EditorBox.TextArea.Caret.BringCaretToView();
        e.Handled = true;
        return true;
    }

    /// <summary>Writes a changed list back, leaving the cursor as far from the end of its line as it was.</summary>
    private void ReplaceList(ChecklistInNote found, DocumentLine line)
    {
        var document = EditorBox.Document;
        var number = line.LineNumber;
        var fromEnd = line.EndOffset - EditorBox.CaretOffset;
        var first = document.GetLineByNumber(found.FirstLine + 1);
        var last = document.GetLineByNumber(found.FirstLine + found.LineCount);
        var written = string.Join(Newline(), found.List.Write());
        var offset = first.Offset;
        if (document.GetText(offset, last.EndOffset - offset) != written)
            document.Replace(offset, last.EndOffset - offset, written);

        var now = document.GetLineByNumber(Math.Min(number, document.LineCount));
        EditorBox.Select(Math.Max(now.EndOffset - fromEnd, now.Offset), 0);
        Dispatcher.UIThread.Post(UpdateChecklistButton);
    }
}
