using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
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
    // <meta http-equiv="refresh" content="5; url=https://example.com">: the one way a page can go somewhere by itself with scripts off.
    [GeneratedRegex(@"<meta\b[^>]*http-equiv\s*=\s*[""']?refresh[""']?[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaRefresh();

    [GeneratedRegex(@"content\s*=\s*[""']?\s*\d*\s*[;,]?\s*url\s*=\s*['""]?([^""'>\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex RefreshTarget();

    /// <summary>Where the page on show sends itself by its own refresh tag. Going there is the page's doing, not the user's, so it isn't followed.</summary>
    private readonly List<Uri> _redirects = [];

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
        FindRedirects(_shownPage);
        HtmlView.Navigate(_pendingPage ?? Blank);
    }

    /// <summary>Notes where the page's refresh tags lead. Only the top of the file is read: that is where they go.</summary>
    private void FindRedirects(Uri? page)
    {
        _redirects.Clear();
        if (page is null)
            return;

        try
        {
            using var reader = new StreamReader(new FileStream(page.LocalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var buffer = new char[64 * 1024];
            var head = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            foreach (Match tag in MetaRefresh().Matches(head))
            {
                if (RefreshTarget().Match(tag.Value) is { Success: true } target
                    && Uri.TryCreate(page, System.Net.WebUtility.HtmlDecode(target.Groups[1].Value), out var resolved))
                    _redirects.Add(resolved);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable here means unreadable by the view too.
        }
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

    /// <summary>
    /// Nothing in the page takes the view anywhere else. A link to another file of the project opens it in Jot, as if it
    /// were chosen in the list; a web or mail link goes to the user's browser; a page sending itself elsewhere is stopped.
    /// </summary>
    private void OnHtmlNavigationStarted(object? sender, WebViewNavigationStartingEventArgs e)
    {
        var target = e.Request;
        if (target is null || IsSamePage(target) || (target == Blank && _shownPage is null))
            return;

        e.Cancel = true;
        FollowLink(target);
    }

    private void OnHtmlNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.Request is { } target)
            FollowLink(target);
    }

    private void FollowLink(Uri target)
    {
        // about:blank here is Back from the first page, and a redirect is the page's doing: neither is followed.
        if (target == Blank || _redirects.Contains(target))
            return;

        if (target.IsFile)
        {
            // Changing the open document rebuilds this view, so not from inside its own event.
            var path = target.LocalPath;
            Dispatcher.UIThread.Post(() => _viewModel?.OpenProjectFile(path));
            return;
        }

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

    // The browser engine's settings aren't exposed by the control, so this talks to it directly through its COM interfaces.
    // ICoreWebView2 starts with get_Settings. ICoreWebView2Settings is a getter and setter for each of: IsScriptEnabled,
    // IsWebMessageEnabled, AreDefaultScriptDialogsEnabled, IsStatusBarEnabled, AreDevToolsEnabled, AreDefaultContextMenusEnabled.

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetSettingsFunction(IntPtr self, out IntPtr settings);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int PutBooleanFunction(IntPtr self, int value);

    private const int GetSettingsSlot = 3;
    private const int PutIsScriptEnabledSlot = 4;
    private const int PutAreDevToolsEnabledSlot = 12;
    private const int PutAreDefaultContextMenusEnabledSlot = 14;

    private static IntPtr SlotOf(IntPtr instance, int slot) => Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size);

    /// <summary>
    /// Switches scripts off in the page view, and the browser's own right-click menu (Back, Save as, Inspect) and developer
    /// tools with them. False if scripts couldn't be switched off, in which case nothing is shown.
    /// </summary>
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
                bool TurnOff(int slot) => Marshal.GetDelegateForFunctionPointer<PutBooleanFunction>(SlotOf(settings, slot))(settings, 0) >= 0;

                // The menu and tools are extras: the page is still safe to show if they stay on.
                TurnOff(PutAreDevToolsEnabledSlot);
                TurnOff(PutAreDefaultContextMenusEnabledSlot);
                return TurnOff(PutIsScriptEnabledSlot);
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
