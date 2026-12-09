using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Jot.App.Sections.Project;
using Jot.UiTests;

var failed = 0;
var passed = 0;

void Equal(string what, object? expected, object? actual)
{
    if (Equals(expected, actual))
    {
        passed++;
        return;
    }

    failed++;
    Console.WriteLine($"FAILED  {what}\n  expected: {expected ?? "(null)"}\n  actual:   {actual ?? "(null)"}");
}

using var app = new AppDriver();

// Long enough that the word far down is well off the screen.
var filler = string.Concat(Enumerable.Range(1, 80).Select(i => $"Paragraph {i} about timber.\n\n"));
app.Put("house/project.json", "{\"Name\":\"House\"}");
app.Put("house/plan.md", $"# Kitchen plan\n\n{filler}Order the walnut worktop before March.\n\n{filler}");
app.Put("house/measurements.txt", string.Concat(Enumerable.Range(1, 200).Select(i => $"line {i}\n")) + "the walnut panel is 600mm\n");
app.Put("house/quotes/folder.json", "{\"Name\":\"Quotes\"}");
app.Put("house/quotes/joinery.md", "# Joinery quote\n\nDoors, fitted.\n");
app.Put("house/empty/folder.json", "{\"Name\":\"Empty\"}");
app.Put("house/links.md", "# Links\n\n[the quote](quotes/joinery.md)\n");
for (var i = 0; i < 40; i++)
    app.Put($"house/elm/{i:00}.md", $"# Elm {i:00}\n\nelm plank\n");
app.Put("garden/project.json", "{\"Name\":\"Garden\"}");
app.Put("garden/beds.md", "# Raised beds\n\nSleepers, treated.\n");

app.Start();

ScrollViewer NoteScroller() => app.Named<Control>("NoteViewer").GetVisualDescendants().OfType<ScrollViewer>().First();

try
{
    // ----- The search tab. -----
    Equal("a new tab", "New tab", app.Titles);
    app.Search("walnut");
    Equal("is named after what is searched for", "Search: walnut", app.Titles);
    app.Press(PhysicalKey.Escape);
    Equal("until the box is cleared", "New tab", app.Titles);

    // ----- Opening results, and going to the match. -----
    app.Search("walnut");
    app.OpenResult("Kitchen plan");
    app.Wait(() => app.Tabs.Tabs.Count == 2 && NoteScroller().Offset.Y > 0);
    Equal("a result opens in a tab of its own", "Search: walnut | House", app.Titles);
    Equal("on its file", "plan.md", app.Project.DocumentPath);
    Equal("scrolled to the match", true, NoteScroller().Offset.Y > 0);
    Equal("which is selected", "walnut", app.Copied());

    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    Equal("the search is as it was", "walnut", app.Home.SearchText);

    app.Tabs.Select(app.Tabs.Tabs[1]);
    app.Wait(() => app.Tabs.Selected == app.Tabs.Tabs[1]);
    NoteScroller().Offset = default;
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.OpenResult("Kitchen plan");
    app.Wait(() => app.Tabs.Selected == app.Tabs.Tabs[1] && NoteScroller().Offset.Y > 0);
    Equal("the same result goes to the tab already open", 2, app.Tabs.Tabs.Count);
    Equal("and to the match again", true, NoteScroller().Offset.Y > 0);

    app.Done(app.Project.ToggleEdit());
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.OpenResult("Kitchen plan");
    app.Wait(() => app.Tabs.Selected == app.Tabs.Tabs[1] && app.Named<AvaloniaEdit.TextEditor>("EditorBox").SelectedText.Length > 0);
    Equal("a tab being edited goes to the match in the editor", "walnut", app.Named<AvaloniaEdit.TextEditor>("EditorBox").SelectedText);
    app.Done(app.Project.ToggleEdit());

    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.OpenResult("measurements.txt");
    app.Wait(() => app.Tabs.Tabs.Count == 3 && app.Named<ScrollViewer>("PlainScroller").Offset.Y > 0);
    Equal("a plain text file is scrolled to its match", true, app.Named<ScrollViewer>("PlainScroller").Offset.Y > 0);
    Equal("and it is selected", "walnut", app.Named<SelectableTextBlock>("PlainText").SelectedText);

    // ----- Results keep their place. -----
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.Search("elm");
    app.OpenResult(string.Concat(app.Home.Results.Last().Title.Select(x => x.Text)));
    ScrollViewer list() => app.Named<ScrollViewer>("PageScroll");
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Wait(() => list().Offset.Y > 0);
    Equal("coming back to the results, they are where they were left", true, list().Offset.Y > 0);
    Equal("with the one opened selected", app.Home.Results.Count - 1, app.Home.SelectedResult);

    // ----- Projects, and folders. -----
    app.Search("garden");
    var before = app.Tabs.Tabs.Count;
    app.OpenResult("Garden");
    app.Wait(() => app.Tabs.Tabs.Count == before + 1 && app.Project.DocumentPath is not null);
    Equal("a project opens on its first file", "beds.md", app.Project.DocumentPath);
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.OpenResult("Garden");
    app.Wait(() => app.Tabs.Selected!.Project is not null);
    Equal("and again goes to its tab", before + 1, app.Tabs.Tabs.Count);

    // The tab on the plan: the other one on this project has a long folder open, with the rest of the list below it.
    app.Tabs.Select(app.Tabs.Tabs.First(x => x.Project?.DocumentPath == "plan.md"));
    app.Pump();
    app.ClickInList("Quotes");
    Equal("a folder shows its first file", Path.Combine("quotes", "joinery.md"), app.Project.DocumentPath);
    Equal("and stays selected", "Quotes", app.Project.SelectedNode?.Name);
    app.ClickInList("Empty");
    Equal("an empty folder leaves what is open", Path.Combine("quotes", "joinery.md"), app.Project.DocumentPath);
    app.ClickInList("Quotes", MouseButton.Right);
    app.Press(PhysicalKey.Escape);
    Equal("a right click selects no folder", "Empty", app.Project.SelectedNode?.Name);

    // ----- Links follow a renamed folder, in the note on screen too. -----
    app.ClickInList("Links");
    app.Done(app.Tabs.RenameFolderAsync(app.Project, "quotes", "Estimates"));
    Equal("the open note's links are changed", true, app.Project.DocumentText.Contains("(estimates/joinery.md)"));
    Equal("and what is drawn", true, app.Project.RenderedText.Contains("(estimates/joinery.md)"));

    FolderNode Node(string name) => app.Project.Tree.First(x => x.Name == name);
    app.Done(app.Project.MoveNodesAsync([Node("Estimates")], Node("Empty")));
    Equal("and when it is moved", true, app.Get("house/links.md").Contains("(empty/estimates/joinery.md)"));
    Equal("on screen as well", true, app.Project.DocumentText.Contains("(empty/estimates/joinery.md)"));
    Equal("with nothing left to clash", false, app.Project.IsConflict);

    // ----- Other tabs on the project follow a move. -----
    var movingFrom = app.Tabs.Selected!;
    app.Done(app.Tabs.OpenInNewTabAsync(app.Project, "plan.md"));
    var other = app.Tabs.Selected!;
    void Move(string what, string into)
    {
        app.Tabs.Select(movingFrom);
        app.Pump();
        app.Done(app.Project.MoveNodesAsync([Node(what)], Node(into)));
        app.Tabs.Select(other);
        app.Pump();
    }

    Move("Kitchen plan", "Empty");
    Equal("another tab keeps a moved file open", Path.Combine("empty", "plan.md"), app.Project.DocumentPath);
    Equal("with it selected", "Kitchen plan", app.Project.SelectedNode?.Name);
    Move("Empty", "elm");
    Equal("and one whose folder is moved", Path.Combine("elm", "empty", "plan.md"), app.Project.DocumentPath);

    // ----- The file list never scrolls sideways, so it always shows the left of its names. -----
    var treeScroller = app.Named<Control>("FileTree").GetVisualDescendants().OfType<ScrollViewer>().First();
    Equal("the file list doesn't scroll sideways", ScrollBarVisibility.Disabled, treeScroller.HorizontalScrollBarVisibility);
    Equal("and is at the left", 0.0, treeScroller.Offset.X);

    // ----- An edit is saved without holding up the screen, and what is typed meanwhile is kept. -----
    var saving = app.Project;
    saving.IsEditing = true;
    saving.DocumentText = "# Renamed plan\n\nSaved in the background.\n";
    Equal("an edit is unsaved", true, saving.IsDirty);
    var save = saving.SaveCommand.ExecuteAsync(null);
    saving.DocumentText += "And typed while it was written.\n";
    app.Done(save);
    Equal("what was typed before the save is in the file", true, app.Get("house/elm/empty/plan.md").Contains("Saved in the background."));
    Equal("what was typed during it is still waiting", true, saving.IsDirty);
    app.Done(saving.SaveCommand.ExecuteAsync(null));
    Equal("and is saved next", true, app.Get("house/elm/empty/plan.md").Contains("typed while it was written"));
    Equal("leaving nothing unsaved", false, saving.IsDirty);
    Equal("the list shows the new title", "Renamed plan", saving.SelectedNode?.Name);

    // ----- The right of the footer is for plugins. -----
    var status = ((Jot.App.MainWindow.MainWindowViewModel)app.Window.DataContext!).PluginStatus;
    TextBlock? FooterText(string text) => app.All<TextBlock>().FirstOrDefault(x => x.Text == text && x.IsEffectivelyVisible);
    Equal("nothing is said until there is something to say", false, status.HasText);
    status.ShowMessage("Sample: all done");
    app.Wait(() => FooterText("Sample: all done") is not null);
    Equal("a plugin's message is shown in the footer", true, FooterText("Sample: all done") is not null);
    Equal("without a spinner or a way to skip", "False False", $"{status.IsBusy} {status.CanSkip}");
    status.ShowMessage("Sample: it went wrong", isWarning: true);
    app.Wait(() => FooterText("Sample: it went wrong") is not null);
    Equal("a warning replaces it", true, status.IsWarning && FooterText("Sample: all done") is null);

    // ----- What plugins did is kept for the session, and shown when the footer is pointed at. -----
    status.Record("Sorter", "Put the notes in order");
    status.Record("Mailer", "Sent the summary");
    Equal("the latest is first in the list", "Mailer|Sorter", string.Join('|', status.History.Select(x => x.Plugin)));
    status.ShowMessage("");
    app.Wait(() => !status.IsWarning && FooterText("Mailer: Sent the summary") is not null || false);
    status.PointerEntered();
    app.Wait(() => FooterText("Put the notes in order") is not null);
    Equal("pointing at the footer lists them", true, status.IsListOpen && FooterText("Put the notes in order") is not null);
    status.PointerLeft();
    app.Wait(() => !status.IsListOpen);
    Equal("and moving away closes the list", false, status.IsListOpen);
}
catch (Exception ex)
{
    failed++;
    Console.WriteLine($"FAILED  {ex}");
}

Console.WriteLine($"{passed} passed, {failed} failed");
app.Dispose();

// The app's own timers would otherwise keep the process going.
Environment.Exit(failed == 0 ? 0 : 1);
