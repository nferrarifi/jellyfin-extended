using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Shows the web client in a window of this app, with the WebView2 runtime that comes with Windows.
/// Closing it only hides it, and the server keeps running.
/// </summary>
internal sealed class ClientWindow : Form
{
    /// <summary>
    /// What starts a message from <see cref="ThemeColorScript"/>, followed by the color.
    /// </summary>
    private const string ThemeColorMessage = "jellyfin-tray:theme-color:";

    /// <summary>
    /// Tells the window the web client's theme color whenever it changes. The client keeps it in its
    /// <c>theme-color</c> meta tag, which it changes with the theme.
    /// </summary>
    private const string ThemeColorScript =
        """
        (() => {
            if (window.top !== window || !window.chrome || !window.chrome.webview) return;
            let last;
            const send = () => {
                const meta = document.querySelector('meta[name="theme-color"]');
                const color = meta ? meta.content : '';
                if (color === last) return;
                last = color;
                window.chrome.webview.postMessage('jellyfin-tray:theme-color:' + color);
            };
            const start = () => {
                send();
                new MutationObserver(send).observe(document.head || document.documentElement, {
                    subtree: true, childList: true, attributes: true, attributeFilter: ['content']
                });
            };
            if (document.readyState === 'loading') {
                document.addEventListener('DOMContentLoaded', start, { once: true });
            } else {
                start();
            }
        })();
        """;

    private static readonly Color _background = Color.FromArgb(16, 16, 16);

    private readonly NavigationBar _navigationBar;
    private readonly StatusPanel _statusPanel;

    private WebView2? _webView;
    private Uri? _serverUrl;
    private bool _isServerRunning;
    private bool _hasLoadedServer;

    /// <summary>
    /// Whether the web client has finished loading a page since the server became ready. Until then the status
    /// panel stays, so the window goes from the starting screen straight to the loaded page.
    /// </summary>
    private bool _isPageShown;
    private bool _showNavigationBar = true;
    private bool _isFullScreen;
    private bool _isExiting;
    private FormWindowState _windowStateBeforeFullScreen;
    private Color _titleBarColor = ThemeColors.Default;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientWindow"/> class.
    /// </summary>
    /// <param name="icon">The icon of the window.</param>
    public ClientWindow(Icon icon)
    {
        Text = "Jellyfin";
        Icon = icon;
        BackColor = _background;
        MinimumSize = new Size(480, 320);
        ClientSize = new Size(1280, 760);
        StartPosition = FormStartPosition.CenterScreen;

        _navigationBar = new NavigationBar();
        _navigationBar.BackButton.Click += (_, _) => _webView?.CoreWebView2?.GoBack();
        _navigationBar.ForwardButton.Click += (_, _) => _webView?.CoreWebView2?.GoForward();
        _navigationBar.ReloadButton.Click += (_, _) => _webView?.CoreWebView2?.Reload();
        _navigationBar.HomeButton.Click += (_, _) => GoHome();

        // Covers the web client while the server is not ready, so these messages never become pages in its history
        _statusPanel = new StatusPanel(icon) { Dock = DockStyle.Fill, BackColor = _background };

        Controls.Add(_statusPanel);
        Controls.Add(_navigationBar);
        UpdateStatus();
        UpdateNavigationBar();
        RestorePlacement();
    }

    /// <summary>
    /// Gets or sets the action called when the window cannot show the web client, with the reason.
    /// The window hides itself before it is called.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<string>? Failed { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the back, forward, reload and home buttons are shown.
    /// They are hidden while a video is full screen either way.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowNavigationBar
    {
        get => _showNavigationBar;
        set
        {
            _showNavigationBar = value;
            UpdateNavigationBar();
        }
    }

    /// <summary>
    /// Gets a value indicating whether the WebView2 runtime is installed, which the window needs.
    /// </summary>
    /// <returns><c>true</c> when it is.</returns>
    public static bool IsRuntimeAvailable()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or DllNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Shows the window and brings it to the front.
    /// </summary>
    public void ShowInFront()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
    }

    /// <summary>
    /// Tells the window that the server is ready at an address. The web client is loaded, or reloaded after the
    /// server was stopped. After a restart from the dashboard it reconnects by itself, so it is left as it is.
    /// </summary>
    /// <param name="serverUrl">The address of the server.</param>
    public void OnServerReady(Uri serverUrl)
    {
        var wasReady = _serverUrl is not null;
        _isServerRunning = true;
        _serverUrl = serverUrl;
        if (!wasReady)
        {
            LoadServer();
        }

        UpdateStatus();
        UpdateNavigationBar();
    }

    /// <summary>
    /// Tells the window that the server is starting.
    /// </summary>
    public void OnServerStarting()
    {
        _isServerRunning = true;
        UpdateStatus();
    }

    /// <summary>
    /// Tells the window that the server has stopped.
    /// </summary>
    public void OnServerStopped()
    {
        _isServerRunning = false;
        _serverUrl = null;
        _isPageShown = false;
        UpdateStatus();
        UpdateNavigationBar();
    }

    /// <summary>
    /// Closes the window for good, as the app is exiting.
    /// </summary>
    public void CloseForExit()
    {
        _isExiting = true;
        Close();
    }

    /// <inheritdoc />
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Again whenever Windows makes the window anew, as the color belongs to the handle
        TitleBar.Apply(Handle, _titleBarColor);

        // Only once, in case Windows makes the window again
        if (_webView is null)
        {
            CreateWebView();
        }
    }

    /// <inheritdoc />
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_webView?.CoreWebView2 is not { } core)
        {
            return;
        }

        // A hidden window needs less memory. Music keeps playing, but nobody can watch a video in it.
        core.MemoryUsageTargetLevel = Visible ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
        if (!Visible)
        {
            _ = core.ExecuteScriptAsync(
                "document.querySelectorAll('video').forEach(v => v.pause());"
                + "if (document.fullscreenElement) { document.exitFullscreen(); }");
        }
    }

    /// <inheritdoc />
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SavePlacement();

        // Only hidden, unless the app exits or Windows shuts down. Once it is really closed, a new one is made.
        if (!_isExiting && e.CloseReason != CloseReason.WindowsShutDown)
        {
            e.Cancel = true;
            SetFullScreen(false);
            Hide();
        }

        base.OnFormClosing(e);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _webView?.Dispose();
            _navigationBar.Dispose();
            _statusPanel.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void OpenOutside(Uri? url)
    {
        if (!ClientUrls.CanOpenOutside(url))
        {
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(url!.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // There is no app for it
        }
    }

    private async void CreateWebView()
    {
        var webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = _background,
            CreationProperties = new CoreWebView2CreationProperties
            {
                UserDataFolder = AppPaths.BrowserProfileDirectory
            }
        };
        _webView = webView;
        Controls.Add(webView);
        ArrangeControls();

        try
        {
            await webView.EnsureCoreWebView2Async().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!webView.IsDisposed)
            {
                Fail($"The Jellyfin window could not be opened, so Jellyfin opens in your browser instead.\n\n{ex.Message}");
            }

            return;
        }

        // Closed while it was starting
        if (webView.IsDisposed || webView != _webView)
        {
            return;
        }

        var core = webView.CoreWebView2;
        core.Settings.IsStatusBarEnabled = false;
#if !DEBUG
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.HistoryChanged += (_, _) => UpdateNavigationBar();
        core.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(core.ContainsFullScreenElement);
        core.DocumentTitleChanged += (_, _) => Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "Jellyfin" : core.DocumentTitle;
        core.ProcessFailed += OnProcessFailed;
        core.NavigationCompleted += OnNavigationCompleted;
        core.WebMessageReceived += OnWebMessageReceived;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(ThemeColorScript).ConfigureAwait(true);
        if (webView.IsDisposed || webView != _webView)
        {
            return;
        }

        _hasLoadedServer = false;
        LoadServer();
        UpdateNavigationBar();
    }

    /// <summary>
    /// Loads the web client once the server is ready and the browser control too. A page that was shown before
    /// the server stopped is reloaded, so the user stays where they were.
    /// </summary>
    private void LoadServer()
    {
        if (_serverUrl is null || _webView?.CoreWebView2 is not { } core)
        {
            return;
        }

        if (_hasLoadedServer && ClientUrls.IsServerUrl(_serverUrl, ClientUrls.Parse(core.Source)))
        {
            core.Reload();
            return;
        }

        _hasLoadedServer = true;
        core.Navigate(_serverUrl.AbsoluteUri);
    }

    private void GoHome()
    {
        if (_serverUrl is not null)
        {
            _webView?.CoreWebView2?.Navigate(_serverUrl.AbsoluteUri);
        }
    }

    private void UpdateStatus()
    {
        if (_serverUrl is not null && _isPageShown)
        {
            _statusPanel.IsPulsing = false;
            _statusPanel.Visible = false;
            return;
        }

        // The panel has the dark colors whatever the client's theme
        SetTitleBarColor(ThemeColors.Default);

        if (_serverUrl is not null)
        {
            _statusPanel.SetText("Jellyfin is starting", "Opening Jellyfin…");
        }
        else if (_isServerRunning)
        {
            _statusPanel.SetText("Jellyfin is starting", "This changes as soon as it is ready.");
        }
        else
        {
            _statusPanel.SetText("The Jellyfin server has stopped", "Start it again from the Jellyfin icon in the notification area.");
        }

        _statusPanel.IsPulsing = _isServerRunning;
        _statusPanel.Visible = true;
        ArrangeControls();
    }

    private void UpdateNavigationBar()
    {
        var core = _webView?.CoreWebView2;
        var isReady = _serverUrl is not null && core is not null;
        _navigationBar.BackButton.Enabled = isReady && core!.CanGoBack;
        _navigationBar.ForwardButton.Enabled = isReady && core!.CanGoForward;
        _navigationBar.ReloadButton.Enabled = isReady;
        _navigationBar.HomeButton.Enabled = isReady;
        _navigationBar.Visible = _showNavigationBar && !_isFullScreen;
    }

    /// <summary>
    /// Puts the controls in the order they are laid out in: the bar at the top, then the web client in the rest,
    /// with the status panel over it.
    /// </summary>
    private void ArrangeControls()
    {
        _webView?.BringToFront();
        _statusPanel.BringToFront();
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        // Even when it failed, the browser control shows why, which is better than a pulse that never ends
        if (!_isPageShown && _serverUrl is not null)
        {
            _isPageShown = true;
            UpdateStatus();
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        var url = ClientUrls.Parse(e.Uri);
        if (ClientUrls.IsOwnPage(url) || (_serverUrl is not null && ClientUrls.IsServerUrl(_serverUrl, url)))
        {
            return;
        }

        // Magnet links go on to the browser control, which asks whether to open the user's torrent client,
        // as a browser does. The page itself stays where it is.
        if (ClientUrls.IsExternalAppLink(url))
        {
            return;
        }

        // Other sites, such as the links on an item's page, open in the user's browser
        e.Cancel = true;
        OpenOutside(url);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // This app has one window, so new ones open in the user's browser
        e.Handled = true;
        OpenOutside(ClientUrls.Parse(e.Uri));
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Only the server's pages are shown, but a message from anything else is left alone all the same
        if (_serverUrl is null || !ClientUrls.IsServerUrl(_serverUrl, ClientUrls.Parse(e.Source)))
        {
            return;
        }

        string message;
        try
        {
            message = e.TryGetWebMessageAsString();
        }
        catch (ArgumentException)
        {
            // Not text, so not one of this app's messages
            return;
        }

        if (message.StartsWith(ThemeColorMessage, StringComparison.Ordinal))
        {
            // A page without a theme color gets the default dark one
            SetTitleBarColor(ThemeColors.TryParse(message[ThemeColorMessage.Length..], out var color) ? color : ThemeColors.Default);
        }
        else if (message.StartsWith(FolderLauncher.OpenFolderMessage, StringComparison.Ordinal))
        {
            // Only an existing file or folder is opened, in Explorer, so the page can't start anything else
            _ = FolderLauncher.Open(message[FolderLauncher.OpenFolderMessage.Length..]);
        }
    }

    private void SetTitleBarColor(Color color)
    {
        if (color == _titleBarColor)
        {
            return;
        }

        _titleBarColor = color;
        if (IsHandleCreated)
        {
            TitleBar.Apply(Handle, color);
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                // The control cannot be used again, so it is made anew
                var webView = _webView;
                _webView = null;
                if (webView is not null)
                {
                    Controls.Remove(webView);
                    webView.Dispose();
                }

                CreateWebView();
                break;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                _webView?.CoreWebView2?.Reload();
                break;
            default:
                // A helper process, which the browser starts again by itself
                break;
        }
    }

    private void Fail(string reason)
    {
        SetFullScreen(false);
        Hide();
        Failed?.Invoke(reason);
    }

    private void SetFullScreen(bool isFullScreen)
    {
        if (isFullScreen == _isFullScreen)
        {
            return;
        }

        _isFullScreen = isFullScreen;
        SuspendLayout();
        if (isFullScreen)
        {
            _windowStateBeforeFullScreen = WindowState;

            // Maximized again without a border, so the window covers the taskbar too
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = _windowStateBeforeFullScreen == FormWindowState.Maximized
                ? FormWindowState.Maximized
                : FormWindowState.Normal;
        }

        UpdateNavigationBar();
        ResumeLayout();
    }

    private void RestorePlacement()
    {
        var placement = WindowPlacement.Load(AppPaths.WindowPlacementFile);
        if (placement is null || !placement.IsVisibleOn(Array.ConvertAll(Screen.AllScreens, s => s.WorkingArea)))
        {
            return;
        }

        StartPosition = FormStartPosition.Manual;
        Bounds = placement.Bounds;
        if (placement.IsMaximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private void SavePlacement()
    {
        if (!Visible)
        {
            return;
        }

        // While full screen or maximized, the size it goes back to is the one to keep
        var isMaximized = _isFullScreen
            ? _windowStateBeforeFullScreen == FormWindowState.Maximized
            : WindowState == FormWindowState.Maximized;
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        new WindowPlacement(bounds, isMaximized).Save(AppPaths.WindowPlacementFile);
    }
}
