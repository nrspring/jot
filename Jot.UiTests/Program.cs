using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Jot.App.Sections.Home;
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
app.Put("house/appendix.md", $"# Appendix\n\n{filler}");
app.Put("house/snippet.md", "# Snippet\n\nRun this:\n\n```\ndotnet build\ndotnet test\n```\n");
app.Put("house/wide.md", "# Wide\n\n```\n" + string.Join(' ', Enumerable.Range(1, 120).Select(i => $"word{i}")) + "\n```\n");
app.Put("house/links.md", "# Links\n\n[the quote](quotes/joinery.md)\n");
for (var i = 0; i < 40; i++)
    app.Put($"house/elm/{i:00}.md", $"# Elm {i:00}\n\nelm plank\n");
app.Put("papers/project.json", "{\"Name\":\"Papers\"}");
app.Put("papers/pricelist.pdf", Pdf(rotate: 0, "Walnut worktop 600mm", "Oak shelf"));
app.Put("papers/sideways.pdf", Pdf(rotate: 90, "Turned page"));
app.Put("garden/project.json", "{\"Name\":\"Garden\"}");
app.Put("garden/beds.md", "# Raised beds\n\nSleepers, treated.\n");
app.Put("garden/seedlings.md", "# Seedlings\n\nLeaves and peelings.\n");
app.Put("garden/watering.md", "# Watering can\n\nSpade, fork, rake.\n");

// The smallest PDF that will do: one page with these lines of text on it.
static string Pdf(int rotate, params string[] lines)
{
    var content = "BT /F1 18 Tf 24 TL 40 240 Td " + string.Join(" T* ", lines.Select(x => $"({x}) Tj")) + " ET";
    string[] objects =
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Rotate {rotate} /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
        $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
    ];
    var pdf = new System.Text.StringBuilder("%PDF-1.4\n");
    var offsets = new List<int>();
    for (var i = 0; i < objects.Length; i++)
    {
        offsets.Add(pdf.Length);
        pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
    }

    var table = pdf.Length;
    pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
    foreach (var offset in offsets)
        pdf.Append($"{offset:0000000000} 00000 n \n");

    return pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF").ToString();
}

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

    // ----- A note opens at its top. -----
    app.ClickInList("Kitchen plan");
    app.Wait(() => app.Project.DocumentPath == "plan.md");
    NoteScroller().Offset = new Vector(0, 600);
    app.Pump();
    Equal("a note can be scrolled", true, NoteScroller().Offset.Y > 0);
    app.ClickInList("Appendix");
    app.Wait(() => app.Project.DocumentPath == "appendix.md");
    app.Pump();
    Equal("the next note opens at the top", 0.0, NoteScroller().Offset.Y);

    // ----- A block of code has a button that copies it. -----
    app.ClickInList("Snippet");
    app.Wait(() => app.Project.DocumentPath == "snippet.md");
    app.Pump(600);
    var codeFrame = app.All<Border>().First(x => x.IsEffectivelyVisible && x.Classes.Contains("CodeBlock"));
    var copyCode = codeFrame.GetVisualDescendants().OfType<Button>().FirstOrDefault();
    Equal("a block of code has a copy button", true, copyCode is not null);
    if (copyCode is not null)
    {
        app.Done(app.Window.Clipboard!.ClearAsync());
        app.Click(copyCode);
        var pasted = app.Window.Clipboard!.TryGetTextAsync();
        app.Done(pasted);
        Equal("which copies the code", "dotnet build\ndotnet test", (pasted.Result ?? string.Empty).ReplaceLineEndings("\n"));
    }

    // ----- A long line of code wraps. -----
    app.ClickInList("Wide");
    app.Wait(() => app.Project.DocumentPath == "wide.md");
    app.Pump(600);
    var wideCode = app.All<TextBlock>().First(x => x.IsEffectivelyVisible && x.Classes.Contains("CodeBlock"));
    Equal("a long line of code runs onto more lines", true, wideCode.Bounds.Height > wideCode.FontSize * 3);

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

    // ----- Keyboard shortcuts. -----
    var main = (Jot.App.MainWindow.MainWindowViewModel)app.Window.DataContext!;
    void FocusTree() => app.All<TreeViewItem>().First(x => x.IsEffectivelyVisible).Focus();
    var tabCount = app.Tabs.Tabs.Count;
    FocusTree();
    app.Press(PhysicalKey.E, RawInputModifiers.Control);
    Equal("Ctrl+E leaves editing", false, app.Project.IsEditing);
    app.Press(PhysicalKey.E, RawInputModifiers.Control);
    Equal("and goes back to it", true, app.Project.IsEditing);

    app.Press(PhysicalKey.T, RawInputModifiers.Control);
    Equal("Ctrl+T opens a new tab", tabCount + 1, app.Tabs.Tabs.Count);
    Equal("and shows it", "New tab", app.Tabs.Selected!.Title);
    app.Press(PhysicalKey.W, RawInputModifiers.Control);
    Equal("Ctrl+W closes the tab showing", tabCount, app.Tabs.Tabs.Count);

    var shown = app.Tabs.Selected;
    app.Press(PhysicalKey.Tab, RawInputModifiers.Control);
    Equal("Ctrl+Tab shows the next tab", true, app.Tabs.Selected != shown);
    app.Press(PhysicalKey.Tab, RawInputModifiers.Control | RawInputModifiers.Shift);
    Equal("and Ctrl+Shift+Tab the one before", shown, app.Tabs.Selected);

    app.Press(PhysicalKey.F1);
    Equal("F1 lists the shortcuts", true, main.IsShortcutsOpen);

    app.Press(PhysicalKey.Escape);
    Equal("and Esc closes the list", false, main.IsShortcutsOpen);

    app.Tabs.Select(app.Tabs.Tabs.First(x => x.Project?.Name == "House"));
    app.Pump();
    FocusTree();
    app.Press(PhysicalKey.P, RawInputModifiers.Control);
    Equal("Ctrl+P asks which file to go to", true, app.All<QuickOpenView>().Any(x => x.IsEffectivelyVisible));
    app.Type("joinery");
    app.Press(PhysicalKey.Enter);
    Equal("and Enter goes to it", "joinery.md", Path.GetFileName(app.Project.DocumentPath));
    Equal("with the question closed", false, app.All<QuickOpenView>().Any(x => x.IsEffectivelyVisible));

    FocusTree();
    app.Press(PhysicalKey.F2);
    Equal("F2 renames the open note", true, app.Project.IsRenamingNote);
    app.Press(PhysicalKey.Escape);
    Equal("and Esc leaves it as it was", false, app.Project.IsRenamingNote);

    FocusTree();
    app.Press(PhysicalKey.Delete);
    Equal("Delete in the list asks about deleting what is selected", true, app.Project.IsDeleteVisible);
    app.Press(PhysicalKey.Escape);
    Equal("and Esc leaves it", false, app.Project.IsDeleteVisible);

    // ----- With no file open, a project's page offers the starred and the recently opened. -----
    app.Tabs.Select(app.Tabs.Tabs.First(x => x.Project?.Name == "Garden"));
    app.Pump();
    var gardenPage = app.Project;
    foreach (var file in new[] { "watering.md", "seedlings.md", "beds.md" })
    {
        gardenPage.OpenFoundFile(file);
        app.Pump(100);
    }

    gardenPage.ToggleDocumentStarCommand.Execute(null);
    gardenPage.OpenFoundFile("seedlings.md");
    app.Pump(100);
    File.Delete(Path.Combine(app.Notes, "garden", "seedlings.md"));
    gardenPage.RefreshAfterOutsideChange();
    app.Pump();
    Equal("a file that has gone leaves the empty page", true, gardenPage.IsDocumentEmpty);
    Equal("it lists what is starred", "Raised beds", string.Join('|', gardenPage.StarredStart.Select(x => x.Title)));
    Equal("and what was opened, but is not starred or gone", "Watering can", string.Join('|', gardenPage.RecentStart.Select(x => x.Title)));
    Equal("shown on the page", true, app.All<TextBlock>().Any(x => x.Text == "STARRED" && x.IsEffectivelyVisible));

    app.Click(app.All<Button>().First(x => x.IsEffectivelyVisible && x.DataContext is StartItem { Title: "Raised beds" }));
    Equal("a click goes to the file", "beds.md", gardenPage.DocumentPath);

    // ----- The list of projects offers what was opened lately. -----
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.Home.ClearSearchCommand.Execute(null);
    app.Home.Reload();
    app.Pump();
    Equal("the newest first", "Raised beds", app.Home.Recent.FirstOrDefault()?.Title);
    Equal("with when it was opened, which drawing it leaves alone", true, app.Home.Recent.All(x => x.OpenedAt.Date == DateTime.Today));
    Equal("shown as a day", true, app.All<TextBlock>().Any(x => x.IsEffectivelyVisible && x.Inlines?.Any(i => i is Avalonia.Controls.Documents.Run { Text: "today" }) == true));
    Equal("without what has gone", false, app.Home.Recent.Any(x => x.Title == "Seedlings"));
    Equal("shown above the projects", true, app.Home.ShowsRecent && app.All<TextBlock>().Any(x => x.Text == "RECENTLY OPENED" && x.IsEffectivelyVisible));

    var tabsBeforeRecent = app.Tabs.Tabs.Count;
    app.Click(app.All<Button>().First(x => x.IsEffectivelyVisible && x.DataContext is RecentRow { Title: "Watering can" }));
    app.Wait(() => app.Tabs.Selected!.Project?.DocumentPath == "watering.md");
    Equal("a click opens it in a tab beside the list", tabsBeforeRecent + 1, app.Tabs.Tabs.Count);

    // ----- A file's context menu can copy it into a new folder. -----
    app.ClickInList("Watering can", MouseButton.Right);
    var copyIntoFolder = app.All<MenuItem>().Single(x => x.Header as string == "Copy into new folder" && x.IsEffectivelyVisible);
    app.Click(copyIntoFolder);
    Equal("the new folder is expanded", true, app.Wait(() => app.Project.Tree.Any(x => x.IsFolder && x.Name == "watering" && x.IsExpanded)));
    Equal("the copy matches the original", app.Get("garden/watering.md"), app.Get("garden/watering/watering.md"));
    Equal("the original stays open", "watering.md", app.Project.DocumentPath);

    // ----- Dialogs share one look. -----
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();
    app.Home.ShowNewProjectCommand.Execute(null);
    app.Pump();
    var dialog = app.All<Border>().First(x => x.Classes.Contains("Dialog") && x.IsEffectivelyVisible);
    Equal("a dialog is the usual width", 480.0, dialog.Bounds.Width);

    Equal("and sits in the middle", true, Math.Abs(dialog.TranslatePoint(new Avalonia.Point(dialog.Bounds.Width / 2, 0), app.Window)!.Value.X - app.Window.Bounds.Width / 2) < 2);
    app.Home.CancelNewProjectCommand.Execute(null);

    // ----- Tabs can be dragged to a new place. -----
    Equal("there are tabs enough to move", true, app.Tabs.Tabs.Count >= 4);
    app.Tabs.Select(app.Tabs.Tabs[0]);
    app.Pump();

    Border TabBox(ProjectTab tab) => app.All<Border>().First(x => x.Classes.Contains("Tab") && x.DataContext == tab && x.IsEffectivelyVisible);

    var dragged = app.Tabs.Tabs[0];
    var passed3 = app.Tabs.Tabs[2];
    var pickUp = TabBox(dragged).TranslatePoint(new Avalonia.Point(TabBox(dragged).Bounds.Width / 2, TabBox(dragged).Bounds.Height / 2), app.Window)!.Value;
    var dropBox = TabBox(passed3);
    var dropAt = dropBox.TranslatePoint(new Avalonia.Point(dropBox.Bounds.Width - 2, dropBox.Bounds.Height / 2), app.Window)!.Value;

    app.Window.MouseMove(pickUp);
    app.Window.MouseDown(pickUp, MouseButton.Left);
    for (var step = 1; step <= 20; step++)
        app.Window.MouseMove(pickUp + (dropAt - pickUp) * (step / 20.0), RawInputModifiers.LeftMouseButton);

    Equal("a tab being dragged is marked", true, dragged.IsDragging);
    app.Window.MouseUp(dropAt, MouseButton.Left);
    app.Pump();
    Equal("dragging a tab past two others moves it three places along", 2, app.Tabs.Tabs.IndexOf(dragged));
    Equal("and shows it", dragged, app.Tabs.Selected);
    Equal("it is no longer marked once dropped", false, dragged.IsDragging);

    // A press and release without moving is a click, and moves nothing.
    var order = app.Tabs.Tabs.ToList();
    app.Click(TabBox(app.Tabs.Tabs[1]));
    Equal("a click leaves the order alone", true, order.SequenceEqual(app.Tabs.Tabs));
    Equal("and shows the tab", order[1], app.Tabs.Selected);

    // ----- Tabs can be closed in groups. -----
    var anchor = app.Tabs.Tabs[1];
    app.Done(app.Tabs.CloseToRightAsync(anchor));
    Equal("closing to the right leaves the tab as the last", anchor, app.Tabs.Tabs.Last());
    Equal("and the ones before it", 2, app.Tabs.Tabs.Count);
    Equal("a tab with none to its right has nothing to close", false, app.Tabs.HasTabsToRight(anchor));

    app.Done(app.Tabs.CloseOthersAsync(anchor));
    Equal("closing the others leaves one", 1, app.Tabs.Tabs.Count);
    Equal("which is the one shown", anchor, app.Tabs.Selected);

    app.Done(app.Tabs.CloseAllTabsAsync());
    Equal("closing all of them leaves a new tab", "New tab", app.Titles);
    Equal("which is shown", app.Tabs.Tabs[0], app.Tabs.Selected);

    // ----- The text of a PDF can be selected and copied. -----
    app.Search("pricelist");
    app.OpenResult("pricelist.pdf");
    app.Wait(() => app.All<PageTextLayer>().Any(x => x.IsEffectivelyVisible && x.Bounds.Width > 0));
    var layer = app.All<PageTextLayer>().First(x => x.IsEffectivelyVisible);
    var text = layer.Page!.Text!;
    Equal("a PDF's text is read", "Walnut worktop 600mm" + Environment.NewLine + "Oak shelf", text.Between(0, text.Length));

    // Where part of the page is on screen, from where it is in the page's bitmap.
    Point OnScreen(Rect box, double across) => layer.TranslatePoint(
        new Point(box.X + box.Width * across, box.Center.Y) * (layer.Bounds.Width / layer.Page!.Image.PixelSize.Width), app.Window)!.Value;

    string Clipboard()
    {
        app.Press(PhysicalKey.C, RawInputModifiers.Control);
        var read = app.Window.Clipboard!.TryGetTextAsync();
        app.Done(read);
        return read.Result ?? string.Empty;
    }

    var firstLine = text.Highlights(0, "Walnut worktop 600mm".Length).Single();
    var (dragFrom, dragTo) = (OnScreen(firstLine, 0.001), OnScreen(firstLine, 0.999));
    app.Window.MouseMove(dragFrom);
    app.Window.MouseDown(dragFrom, MouseButton.Left);
    app.Window.MouseMove(dragTo, RawInputModifiers.LeftMouseButton);
    app.Window.MouseUp(dragTo, MouseButton.Left);
    app.Pump();
    Equal("dragging along a line selects it", "Walnut worktop 600mm", layer.SelectedText);
    Equal("and Ctrl+C copies it", "Walnut worktop 600mm", Clipboard());

    var word = OnScreen(text.Highlights(0, 6).Single(), 0.5);
    app.Pump(600);
    for (var click = 0; click < 2; click++)
    {
        app.Window.MouseDown(word, MouseButton.Left);
        app.Window.MouseUp(word, MouseButton.Left);
    }

    app.Pump();
    Equal("a double-click selects a word", "Walnut", layer.SelectedText);
    app.Press(PhysicalKey.A, RawInputModifiers.Control);
    Equal("Ctrl+A selects the page", "Walnut worktop 600mm" + Environment.NewLine + "Oak shelf", Clipboard());

    // A turned page: the text has to be found where it is drawn, running down the page.
    app.Search("sideways");
    app.OpenResult("sideways.pdf");
    app.Wait(() => app.All<PageTextLayer>().Any(x => x.IsEffectivelyVisible && x.Page?.Text?.Length == "Turned page".Length));
    var turned = app.All<PageTextLayer>().First(x => x.IsEffectivelyVisible);
    var bitmap = (Avalonia.Media.Imaging.WriteableBitmap)turned.Page!.Image;
    var shaded = turned.Page.Text!.Highlights(0, turned.Page.Text.Length);
    var area = shaded.Aggregate((a, b) => a.Union(b));
    Equal("a turned page's text runs down it", true, area.Height > area.Width);
    Equal("and is where the ink is", true, InkShare(bitmap, area) > 0.99);
}
catch (Exception ex)
{
    failed++;
    Console.WriteLine($"FAILED  {ex}");
}

// How much of a page's dark pixels lies inside the box.
static double InkShare(Avalonia.Media.Imaging.WriteableBitmap bitmap, Rect box)
{
    using var buffer = bitmap.Lock();
    int all = 0, inside = 0;
    for (var y = 0; y < buffer.Size.Height; y++)
    for (var x = 0; x < buffer.Size.Width; x++)
    {
        if (System.Runtime.InteropServices.Marshal.ReadByte(buffer.Address, y * buffer.RowBytes + x * 4) > 128)
            continue;

        all++;
        if (box.Inflate(4).Contains(new Point(x, y)))
            inside++;
    }

    return all == 0 ? 0 : (double)inside / all;
}

Console.WriteLine($"{passed} passed, {failed} failed");
app.Dispose();

// The app's own timers would otherwise keep the process going.
Environment.Exit(failed == 0 ? 0 : 1);
