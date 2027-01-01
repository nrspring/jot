using Avalonia.Input;
using Avalonia.Interactivity;

namespace Jot.App.Sections.Project;

/// <summary>
/// The keyboard shortcuts of a project's page: Ctrl+E to switch between reading and editing, Ctrl+P to go to a file by name,
/// F2 to rename and Delete to delete in the file list. The ones that work anywhere in the window are the window's own.
/// All are listed in <see cref="Jot.App.MainWindow.ShortcutHelp"/>, which the footer's help button shows.
/// </summary>
public partial class ProjectView
{
    private void SetUpShortcuts()
    {
        // Heard before whatever has the cursor, such as the editor.
        AddHandler(KeyDownEvent, OnProjectShortcut, RoutingStrategies.Tunnel);
        FileTree.KeyDown += OnTreeKeyDown;
    }

    /// <summary>True while a box is over the page, which is then the one the keys are for.</summary>
    private bool IsAskingSomething => _viewModel is { IsDeleteVisible: true } or { IsNewItemVisible: true } or { IsReviewVisible: true }
                                      || TableEditor.IsVisible || ChecklistEditor.IsVisible || LinkPicker.IsVisible || QuickOpen.IsVisible;

    private void OnProjectShortcut(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { } vm || !IsEffectivelyVisible || IsAskingSomething || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            return;

        var command = e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta;
        if (command && e.Key == Key.E && vm.CanEdit)
            _ = vm.ToggleEditCommand.ExecuteAsync(null);
        else if (command && e.Key == Key.P)
            _ = GoToFileAsync(vm);
        else if (e.Key == Key.F2 && e.KeyModifiers == KeyModifiers.None && !vm.IsRenaming && !vm.IsRenamingNote)
            Rename(vm);
        else
            return;

        e.Handled = true;
    }

    /// <summary>Ctrl+P: asks for a note or file by name, and shows it.</summary>
    private async Task GoToFileAsync(ProjectViewModel vm)
    {
        if (await QuickOpen.Ask(vm.FilesToLink()) is { } file)
            vm.OpenFoundFile(file.RelativePath);
    }

    /// <summary>F2: renames the folder selected in the list, or else the note that is open (its title), or else the file selected.</summary>
    private static void Rename(ProjectViewModel vm)
    {
        if (vm.SelectedNode is { IsPlaceholder: false, IsFolder: true } folder)
            vm.ShowRenameFolder(folder);
        else if (vm.CanRenameNote)
            vm.BeginNoteRename();
        else if (vm.SelectedNode is { IsFile: true } file)
            vm.ShowRenameFile(file);
    }

    /// <summary>Delete in the file list deletes what is selected there, after asking. Anywhere else it is for the text.</summary>
    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || e.KeyModifiers != KeyModifiers.None || _viewModel is not { } vm || IsAskingSomething)
            return;

        var doomed = SelectedItemsToActOn();
        if (doomed.Count == 0)
            return;

        vm.AskToDelete(doomed);
        e.Handled = true;
    }
}
