using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Jot.App.Sections.Project;

/// <summary>
/// The web page view. A page is shown by the system's browser engine, so it looks as it does in a browser, but with
/// scripts switched off and links sent to the real browser: a page in a notes folder may have come from anywhere.
/// </summary>
public partial class ProjectView
{
    private static readonly Uri Blank = new("about:blank");

    /// <summary>True once the browser view is made and scripts are off in it, which has to be before it loads anything.</summary>
    private bool _htmlReady;

    /// <summary>The page to show as soon as the view is ready.</summary>
    private Uri? _pendingPage;

    /// <summary>The page on show, so a click on a link inside it is told from a move to somewhere else.</summary>
    private Uri? _shownPage;

    private void SetUpHtmlView()
    {
        HtmlView.EnvironmentRequested += OnHtmlEnvironmentRequested;
        HtmlView.AdapterCreated += OnHtmlAdapterCreated;
        HtmlView.AdapterDestroyed += (_, _) => _htmlReady = false;
        HtmlView.NavigationStarted += OnHtmlNavigationStarted;
        HtmlView.NewWindowRequested += OnHtmlNewWindowRequested;
    }

    /// <summary>Points the page at what the view model says is open, or at nothing.</summary>
    private void ShowHtml()
    {
        var path = _viewModel?.HtmlFilePath;
        _pendingPage = path is null ? null : new Uri(path);
        NavigateHtml();
    }

    private void NavigateHtml()
    {
        if (!_htmlReady)
            return;

        _shownPage = _pendingPage;
        HtmlView.Navigate(_pendingPage ?? Blank);
    }

    /// <summary>The browser engine keeps its profile in a folder; by default that is beside the program, which may not be writable.</summary>
    private static void OnHtmlEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        if (e is WindowsWebView2EnvironmentRequestedEventArgs windows)
            windows.UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jot", "WebView2");
    }

    private void OnHtmlAdapterCreated(object? sender, WebViewAdapterEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!OperatingSystem.IsWindows() || !TurnScriptsOff())
            {
                // Without a way to switch scripts off, a page is not shown at all.
                _htmlReady = false;
                _viewModel?.ShowToast("Jot can't show web pages on this computer. Use Open in browser instead.");
                return;
            }

            _htmlReady = true;
            NavigateHtml();
        });
    }

    /// <summary>Links go to the user's browser. Nothing in the page is allowed to take the view somewhere else.</summary>
    private void OnHtmlNavigationStarted(object? sender, WebViewNavigationStartingEventArgs e)
    {
        var target = e.Request;
        if (target is null || target == Blank || IsSamePage(target))
            return;

        e.Cancel = true;
        OpenInBrowser(target);
    }

    private void OnHtmlNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.Request is { } target)
            OpenInBrowser(target);
    }

    /// <summary>True for the page on show, or a place inside it such as <c>#section</c>.</summary>
    private bool IsSamePage(Uri target) =>
        _shownPage is not null && target.IsFile && string.Equals(target.LocalPath, _shownPage.LocalPath, StringComparison.OrdinalIgnoreCase);

    private static void OpenInBrowser(Uri target)
    {
        // Web addresses and mail links only: a page must not be able to start a program.
        if (target.Scheme is not ("http" or "https" or "mailto"))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Nothing to open it with; there is nobody to tell that would care.
        }
    }

    #region Switching scripts off

    // The browser engine's settings aren't exposed by the control, so this talks to it directly: two calls through its COM
    // interfaces. ICoreWebView2 starts with get_Settings; ICoreWebView2Settings has get_IsScriptEnabled then put_IsScriptEnabled.

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetSettingsFunction(IntPtr self, out IntPtr settings);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int PutBooleanFunction(IntPtr self, int value);

    private const int GetSettingsSlot = 3;
    private const int PutIsScriptEnabledSlot = 4;

    private static IntPtr SlotOf(IntPtr instance, int slot) => Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size);

    /// <summary>Switches scripts off in the page view. False if it couldn't be done, in which case nothing is shown.</summary>
    private bool TurnScriptsOff()
    {
        try
        {
            if (HtmlView.TryGetPlatformHandle() is not IWindowsWebView2PlatformHandle { CoreWebView2: var webView } || webView == IntPtr.Zero)
                return false;

            var getSettings = Marshal.GetDelegateForFunctionPointer<GetSettingsFunction>(SlotOf(webView, GetSettingsSlot));
            if (getSettings(webView, out var settings) < 0 || settings == IntPtr.Zero)
                return false;

            try
            {
                var putScriptEnabled = Marshal.GetDelegateForFunctionPointer<PutBooleanFunction>(SlotOf(settings, PutIsScriptEnabledSlot));
                return putScriptEnabled(settings, 0) >= 0;
            }
            finally
            {
                Marshal.Release(settings);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or MarshalDirectiveException or AccessViolationException)
        {
            return false;
        }
    }

    #endregion
}
