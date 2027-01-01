namespace Jot.App.MainWindow;

/// <summary>One line of the shortcuts list: the keys, and what they do.</summary>
public sealed record ShortcutItem(string Keys, string What);

/// <summary>A heading and the shortcuts under it.</summary>
public sealed record ShortcutGroup(string Title, IReadOnlyList<ShortcutItem> Items);

/// <summary>
/// What the footer's help button lists. Keep it in step with the handlers: the window's (<see cref="MainWindow"/>),
/// the project page's and the tree's (in ProjectView).
/// </summary>
public static class ShortcutHelp
{
    public static IReadOnlyList<ShortcutGroup> Groups { get; } =
    [
        new("Tabs",
        [
            new("Ctrl+T", "New tab"),
            new("Ctrl+W", "Close the tab"),
            new("Ctrl+Tab", "Next tab"),
            new("Ctrl+Shift+Tab", "Previous tab"),
            new("Ctrl+Shift+F", "Search every project"),
            new("Middle click", "Close a tab")
        ]),
        new("Project",
        [
            new("Ctrl+P", "Go to a note or file by name"),
            new("F2", "Rename the selected folder, the open note's title, or the selected file"),
            new("Delete", "Delete the selected items (in the file list)")
        ]),
        new("Writing",
        [
            new("Ctrl+E", "Switch between reading and editing"),
            new("Ctrl+S", "Save now"),
            new("Ctrl+K", "Insert a link"),
            new("Ctrl+Shift+V", "Paste as plain text"),
            new("Tab", "Next cell in a table, or move a checklist item in (Shift+Tab goes back)"),
            new("Enter", "Next item, in a checklist"),
            new("Ctrl+0", "Reset the zoom (Ctrl and the mouse wheel zoom)")
        ]),
        new("Help",
        [
            new("F1", "Show or hide this list"),
            new("Esc", "Close a box or this list")
        ])
    ];
}
