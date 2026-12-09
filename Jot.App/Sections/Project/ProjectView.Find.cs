using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.Services.Search;

namespace Jot.App.Sections.Project;

/// <summary>Going to what a search found in the file it opened: it is scrolled to and selected.</summary>
public partial class ProjectView
{
    private void OnShowWordsRequested(object? sender, EventArgs e) => QueueShowWords();

    // Posted, so the file has been laid out by the time it is looked through.
    private void QueueShowWords() => Dispatcher.UIThread.Post(ShowWords, DispatcherPriority.Background);

    private void ShowWords()
    {
        // Until the page is on screen with the file open there is nowhere to go: this is called again when it is.
        if (_viewModel is not { WordsToShow: { } wanted } vm || TopLevel.GetTopLevel(this) is null || vm.DocumentPath is not { } open)
            return;

        vm.ForgetWordsToShow();
        if (!open.Equals(wanted.Path, StringComparison.OrdinalIgnoreCase))
            return;

        UpdateLayout();
        if (vm.IsRenderedView)
            ShowInNote(vm.DocumentTitle, wanted.Words);
        else if (vm.IsPlainView)
            ShowInText(vm.DocumentTitle, wanted.Words);
        else if (vm.IsEditorVisible)
            ShowInEditor(vm.DocumentTitle, wanted.Words);
    }

    private void ShowInNote(string title, IReadOnlyList<string> words)
    {
        var blocks = TextBlocks();
        if (ProjectSearch.Spot(blocks.Select(TextOf).ToList(), title, words) is not { } spot)
            return;

        SelectBetween((spot.Piece, spot.Start), (spot.Piece, spot.Start + spot.Length), blocks);

        var block = blocks[spot.Piece];
        if (NoteViewer.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is not { } scroller)
            return;

        // How far into a long block the words are is judged by how far into its text they are.
        var into = block.Bounds.Height * spot.Start / Math.Max(1, TextOf(block).Length);
        if (block.TranslatePoint(new Point(0, into), scroller) is { } at)
            ScrollTo(scroller, at.Y);
    }

    private void ShowInText(string title, IReadOnlyList<string> words)
    {
        if (OffsetOf(PlainText.Text ?? string.Empty, title, words) is not { } found)
            return;

        PlainText.SelectionStart = found.Start;
        PlainText.SelectionEnd = found.Start + found.Length;

        var line = PlainText.TextLayout.HitTestTextPosition(found.Start);
        if (PlainText.TranslatePoint(new Point(0, line.Y), PlainScroller) is { } at)
            ScrollTo(PlainScroller, at.Y);
    }

    private void ShowInEditor(string title, IReadOnlyList<string> words)
    {
        if (OffsetOf(EditorBox.Text, title, words) is not { } found)
            return;

        EditorBox.Select(found.Start, found.Length);
        var location = EditorBox.Document.GetLocation(found.Start);
        EditorBox.ScrollTo(location.Line, location.Column);
    }

    /// <summary>Where the words are in a file's text, looked at line by line.</summary>
    private static (int Start, int Length)? OffsetOf(string text, string title, IReadOnlyList<string> words)
    {
        var lines = text.Split('\n');
        if (ProjectSearch.Spot(lines, title, words) is not { } spot)
            return null;

        return (lines.Take(spot.Piece).Sum(x => x.Length + 1) + spot.Start, spot.Length);
    }

    /// <summary>Scrolls so that what is <paramref name="y"/> down from the top of the view comes a third of the way down it.</summary>
    private static void ScrollTo(ScrollViewer scroller, double y) =>
        scroller.Offset = new Vector(scroller.Offset.X, Math.Max(0, scroller.Offset.Y + y - scroller.Viewport.Height / 3));
}
