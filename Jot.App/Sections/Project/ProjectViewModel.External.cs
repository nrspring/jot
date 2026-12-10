using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>
    /// Opens the workbook in Excel for editing. Without Excel it goes to whatever the system opens .xlsx files with.
    /// Jot notices when the file has changed and shows the new version when the user comes back.
    /// </summary>
    [RelayCommand]
    public void OpenInExcel()
    {
        if (DocumentPath is not { } path || !IsSpreadsheet)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            if (!TryStartExcel(full))
                Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });

            DownloadNotice = "Opened for editing. Changes show here when you come back.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the workbook: {ex.Message}");
        }
    }

    /// <summary>Opens a file Jot can't show in the program the computer uses for it. Never a program or script: a file that runs when opened is not opened.</summary>
    [RelayCommand]
    public void OpenUnshown()
    {
        if (DocumentPath is not { } path || !CanOpenUnshown)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true })?.Dispose();
            DownloadNotice = "Opened. Changes show here when you come back.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the file: {ex.Message}");
        }
    }

    /// <summary>Opens a file that a viewer plugin shows in the program the system uses for it, to edit it there. Jot shows the new version when the user comes back.</summary>
    [RelayCommand]
    public void OpenInApp()
    {
        if (DocumentPath is not { } path || !IsViewerPage)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            DownloadNotice = "Opened. Changes show here when you come back.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the file: {ex.Message}");
        }
    }

    /// <summary>Opens the page in the system's browser, to use it as a page: with its scripts, and links that can be followed.</summary>
    [RelayCommand]
    public void OpenInBrowser()
    {
        if (DocumentPath is not { } path || !IsHtml)
            return;

        var full = Path.Combine(Project.Path, path);
        if (!File.Exists(full))
        {
            ShowToast("This file no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            DownloadNotice = "Opened in your browser.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the page: {ex.Message}");
        }
    }

    /// <summary>Opens a folder from the list in the system's file manager: File Explorer, or Finder on a Mac.</summary>
    public void OpenFolder(FolderNode node)
    {
        // The separator on the end says it is the folder that is meant. Without it Windows may run a program of the
        // same name sitting beside it.
        var full = Path.TrimEndingDirectorySeparator(FullPathOf(node)) + Path.DirectorySeparatorChar;
        if (!Directory.Exists(full))
        {
            ShowToast("This folder no longer exists. Refresh to see what is there now.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowToast($"Jot couldn't open the folder: {ex.Message}");
        }
    }

    /// <summary>Starts Excel itself, if it is installed, so it is Excel that opens the file and not some other program. False if it isn't.</summary>
    private static bool TryStartExcel(string file)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("excel.exe", $"\"{file}\"") { UseShellExecute = true });
                return true;
            }

            if (OperatingSystem.IsMacOS())
            {
                var start = new ProcessStartInfo("open") { UseShellExecute = false };
                start.ArgumentList.Add("-a");
                start.ArgumentList.Add("Microsoft Excel");
                start.ArgumentList.Add(file);
                using var process = Process.Start(start);
                process?.WaitForExit(3000);
                return process is { ExitCode: 0 };
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // Not installed: the caller falls back to the default program.
        }

        return false;
    }
}
