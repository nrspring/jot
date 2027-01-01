using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using ColorTextBlock.Avalonia;
using Jot.App.Sections.Project;

namespace Jot.UiTests;

/// <summary>Tables edited where they stand in the formatted view. They need nothing from the other checks, so they can be run on their own.</summary>
public static class TablesInNote
{
    // So that there is somewhere to scroll to.
    private const string Filler = "\none\n\ntwo\n\nthree\n\nfour\n\nfive\n\nsix\n\nseven\n\neight\n\nnine\n\nten\n\neleven\n\ntwelve\n";

    private const string Note = "# Costs\n\nBefore\n\n| Item | Price |\n|---|---|\n| **Oak** | 5 |\n| [Doors](other.md) | 7 |\n\n- [ ] buy\n\nBetween\n\n| Who | When |\n| --- | --- |\n| Ann | May |\n\nAfter\n" + Filler;

    public static void Put(AppDriver app)
    {
        app.Put("tables/project.json", "{\"Name\":\"Tables\"}");
        app.Put("tables/costs.md", Note);
        app.Put("tables/other.md", "# Other note\n\nDoors.\n");
    }

    public static void Check(AppDriver app, Action<string, object?, object?> equal)
    {
        app.Search("Costs");
        app.OpenResult("Costs");
        app.Wait(() => app.Project.DocumentPath == "costs.md");

        List<TableEditorView> Open() => app.All<TableEditorView>().Where(x => x.Name is null && x.IsEffectivelyVisible).ToList();
        TextBox Cell(int row, int column) => Open().Single().GetVisualDescendants().OfType<TextBox>().Single(x => Equals(x.Tag, (row, column)));
        CTextBlock Words(string text) => app.All<CTextBlock>().First(x => x.IsEffectivelyVisible && x.Text == text);
        int Drawn() => app.All<Border>().Count(x => x.IsEffectivelyVisible && x.Classes.Contains("Table"));
        string Text() => app.Project.DocumentText.ReplaceLineEndings("\n");
        Point At(Visual x) => x.TranslatePoint(new Point(6, x.Bounds.Height / 2), app.Window)!.Value;

        equal("tables are drawn until they are clicked", "0 open, 2 drawn", $"{Open().Count} open, {Drawn()} drawn");

        var oak = Words("Oak");
        var scroll = app.Named<Control>("NoteViewer").GetVisualDescendants().OfType<ScrollViewer>().First();
        var oakAt = At(oak);
        app.Click(oak);
        equal("a click on a cell opens the table there", "1 open, 1 drawn", $"{Open().Count} open, {Drawn()} drawn");
        equal("with the cursor in that cell, as it is written", "**Oak** True", $"{Cell(1, 0).Text} {Cell(1, 0).IsFocused}");
        equal("at the end of it", 7, Cell(1, 0).CaretIndex);
                var top = Cell(1, 0).TranslatePoint(default, app.Window)!.Value.Y;
        equal("and the cell still level with the mouse", true, top <= oakAt.Y && oakAt.Y <= top + Cell(1, 0).Bounds.Height);

        var editor = Open().Single();
        app.Type("!");
        app.Type("?");
        equal("typing changes the note", true, Text().Contains("| **Oak**!?"));
        equal("and leaves the cursor where it is", true, ReferenceEquals(editor, Open().Single()) && Cell(1, 0).IsFocused);
        equal("and is saved", true, app.Wait(() => app.Get("tables/costs.md").Contains("**Oak**!?")));
        equal("which doesn't close the table either", true, ReferenceEquals(editor, Open().Single()) && Cell(1, 0).IsFocused);

        app.Press(PhysicalKey.Z, RawInputModifiers.Control);
        equal("undone, the note is as it was, spacing and all", Note, Text());

        app.Press(PhysicalKey.Tab);
        app.Type("6");
        equal("Tab goes to the next cell", "6", Cell(1, 1).Text);
        app.Click(editor.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "AddRowButton"));
        equal("a row can be added", 4, editor.GetVisualDescendants().OfType<TextBox>().Count(x => x.Tag is (_, 0)));
        app.Type("new");

        // The list between the two tables is still worked in, and doesn't confuse which table is which.
        app.Press(PhysicalKey.Escape);
        equal("Escape puts the drawn table back", "0 open, 2 drawn", $"{Open().Count} open, {Drawn()} drawn");
        equal("where it was", 0d, scroll.Offset.Y);
        equal("with the changes", true, Words("new").IsEffectivelyVisible);
        equal("and nothing else in the note changed", true, Text().EndsWith("\n\n- [ ] buy\n\nBetween\n\n| Who | When |\n| --- | --- |\n| Ann | May |\n\nAfter\n" + Filler));
        app.Press(PhysicalKey.E, RawInputModifiers.Control);
        equal("the keys still reach the page after that", true, app.Project.IsEditing);
        app.Done(app.Project.ToggleEdit());

        // From one table straight to the other.
        app.Click(Words("new"));
        app.Type("er");
        app.Click(Words("Ann"));
        equal("a click in another table moves to it", "Ann", Cell(1, 0).Text);
        equal("and the first is drawn with its changes", true, Words("newer").IsEffectivelyVisible);
        app.Type("a");
        equal("which is the one then changed", true, Text().Contains("| Anna | May"));

        // Headings of dashes stop it being read as a table, and must not send the next change to another one.
        Cell(0, 0).Text = "-";
        Cell(0, 1).Text = "-";
        app.Pump();
        Cell(0, 1).Text = "When";
        app.Pump();
        equal("headings typed as dashes are still its own", true, Text().Contains("| -    | When |") && Text().Contains("| Item"));

        app.Click(Words("After"));
        equal("a click elsewhere closes it", "0 open, 2 drawn", $"{Open().Count} open, {Drawn()} drawn");

        var twice = At(Words("When"));
        app.Window.MouseMove(twice);
        foreach (var _ in new[] { 1, 2 })
        {
            app.Window.MouseDown(twice, MouseButton.Left);
            app.Window.MouseUp(twice, MouseButton.Left);
            app.Pump(50);
        }

        equal("a double click selects what is in the cell", "When True", $"{Cell(0, 1).SelectedText} {Cell(0, 1).IsFocused}");
        app.Press(PhysicalKey.Escape);

        // Dragging still selects text.
        var from = At(Words("Item"));
        var to = At(Words("newer")) + new Vector(20, 0);
        app.Window.MouseMove(from);
        app.Window.MouseDown(from, MouseButton.Left);
        app.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        app.Window.MouseUp(to, MouseButton.Left);
        app.Pump();
        equal("a drag over a table selects and doesn't open it", "0 True", $"{Open().Count} {app.Copied().Contains("Price")}");

        app.Click(Words("6"));
        app.Project.DocumentText = Text().Replace("| 6 ", "| 8 ");
        app.Pump();
        equal("a change from elsewhere closes the table and shows", "0 True", $"{Open().Count} {Words("8").IsEffectivelyVisible}");

        app.Click(Words("8"));
        app.Done(app.Project.ToggleEdit());
        equal("switching to the text closes it", 0, Open().Count);
        app.Done(app.Project.ToggleEdit());

        // A link in a cell is followed, not edited.
        var doors = Words("Doors");
        var link = At(doors);
        app.Window.MouseMove(link);
        app.Window.MouseDown(link, MouseButton.Left);
        app.Window.MouseUp(link, MouseButton.Left);
        equal("a link in a cell still works", true, app.Wait(() => app.Project.DocumentPath == "other.md"));
        equal("and opens no table", 0, Open().Count);
    }
}
