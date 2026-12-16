using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// The tray icon and its menu, and the server they control.
/// </summary>
internal sealed class TrayContext : ApplicationContext
{
    private const string AppName = "Jellyfin";
    private const string StartupCompleteMessage = "Startup complete";

    /// <summary>
    /// How long the server gets to stop by itself. It may have to finish work on its database.
    /// </summary>
    private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(60);

    private readonly Icon _icon;
    private readonly LogWindow _logWindow;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;

#pragma warning disable CA2213 // The menu disposes its items
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _browserItem;
    private readonly ToolStripMenuItem _logItem;
    private readonly ToolStripMenuItem _startItem;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _navigationButtonsItem;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _exitItem;
#pragma warning restore CA2213

    private readonly ServerProcess _server;
    private readonly TraySettings _settings = TraySettings.Load(AppPaths.SettingsFile);
    private readonly SynchronizationContext _uiContext;
    private volatile string? _configDirectory;
    private ClientWindow? _clientWindow;
    private SplashWindow? _splashWindow;
    private Action? _balloonClicked;
    private bool _isExiting;
    private bool _isReady;
    private bool _hasOpenedOnLaunch;

    /// <summary>
    /// Whether Jellyfin opens in the user's browser, as the app window cannot be used.
    /// </summary>
    private bool _useBrowser;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrayContext"/> class.
    /// </summary>
    /// <param name="serverPath">The path of the server.</param>
    /// <param name="arguments">The arguments to start the server with.</param>
    public TrayContext(string serverPath, IReadOnlyList<string> arguments)
    {
        using (var stream = typeof(TrayContext).Assembly.GetManifestResourceStream("Jellyfin.ico")!)
        {
            _icon = new Icon(stream);
        }

        _logWindow = new LogWindow(_icon) { SessionEnding = OnSessionEnding };

        // Creates the window without showing it, so it is told when Windows shuts down
        _ = _logWindow.Handle;
        _uiContext = SynchronizationContext.Current!;

        _statusItem = new ToolStripMenuItem { Enabled = false };

        // The default item, in bold, as it is what clicking the icon does
        _openItem = new ToolStripMenuItem("Open Jellyfin", null, (_, _) => OpenApp());
        _openItem.Font = new Font(_openItem.Font, FontStyle.Bold);
        _browserItem = new ToolStripMenuItem("Open in browser", null, (_, _) => OpenInBrowser());
        _logItem = new ToolStripMenuItem("Open console", null, (_, _) => ToggleLogWindow());
        _startItem = new ToolStripMenuItem("Start server", null, (_, _) => StartServer());
        _navigationButtonsItem = new ToolStripMenuItem("Show navigation buttons", null, (_, _) => ToggleNavigationButtons());
        _startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartup());

        // Opens on hover. It stays open after an option is clicked, so several can be changed in a row.
        _settingsItem = new ToolStripMenuItem("Settings");
        _settingsItem.DropDownItems.AddRange([_navigationButtonsItem, _startupItem]);
        _settingsItem.DropDown.Closing += KeepOpenOnSettingClick;
        _exitItem = new ToolStripMenuItem("Exit", null, async (_, _) => await ExitAsync().ConfigureAwait(true));

        _menu = new ContextMenuStrip();
        _menu.Items.AddRange(
        [
            _statusItem,
            new ToolStripSeparator(),
            _openItem,
            _browserItem,
            _logItem,
            _startItem,
            new ToolStripSeparator(),
            _settingsItem,
            _exitItem
        ]);
        _menu.Opening += (_, _) => UpdateMenu();
        _menu.Closing += KeepOpenOnSettingClick;

        _notifyIcon = new NotifyIcon { Icon = _icon, ContextMenuStrip = _menu, Visible = true };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                OpenApp();
            }
        };
        _notifyIcon.BalloonTipClicked += (_, _) => _balloonClicked?.Invoke();

        _server = new ServerProcess(serverPath, arguments)
        {
            OutputReceived = OnOutputReceived,
            Exited = () => _uiContext.Post(_ => OnServerExited(), null)
        };

        SetStatus("Starting");
        _uiContext.Post(async _ => await StartAsync().ConfigureAwait(true), null);
    }

    /// <summary>
    /// Opens Jellyfin, as clicking the icon does. This can be called from any thread.
    /// </summary>
    public void ShowMainWindow() => _uiContext.Post(_ => OpenApp(), null);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _notifyIcon.Dispose();
            _menu.Dispose();
            _clientWindow?.Dispose();
            _splashWindow?.Dispose();
            _logWindow.Dispose();
            _server.Dispose();
            _icon.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void ShowError(string message)
        => MessageBox.Show(message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);

    /// <summary>
    /// Two servers cannot use the same data and port, so this offers to stop one that is already running,
    /// for example in a terminal.
    /// </summary>
    /// <returns><c>false</c> when there is still another server running.</returns>
    private static async Task<bool> StopOtherServersAsync()
    {
        var others = Process.GetProcessesByName("jellyfin");
        try
        {
            if (others.Length == 0)
            {
                return true;
            }

            var answer = MessageBox.Show(
                "A Jellyfin server is already running outside of this app.\n\nStop it and start it here instead?",
                AppName,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return false;
            }

            await Task.WhenAll(others.Select(p => ServerProcess.StopAsync(p, _stopTimeout))).ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowError($"The running Jellyfin server could not be stopped.\n\n{ex.Message}");
            return false;
        }
        finally
        {
            foreach (var other in others)
            {
                other.Dispose();
            }
        }
    }

    private async Task StartAsync()
    {
        var canStart = await StopOtherServersAsync().ConfigureAwait(true);
        if (_isExiting)
        {
            return;
        }

        if (canStart)
        {
            StartServer();
        }
        else
        {
            ExitThread();
        }
    }

    private void StartServer()
    {
        try
        {
            SetStatus("Starting");
            _server.Start();
            _clientWindow?.OnServerStarting();

            // Opened now, rather than once the server is ready, so its starting screen shows that Jellyfin is
            // on its way. Only at launch: a start from the menu later leaves the windows as they are.
            if (!_hasOpenedOnLaunch)
            {
                _hasOpenedOnLaunch = true;
                OpenApp();
            }
        }
        catch (Win32Exception ex)
        {
            SetStatus("Stopped");
            ShowError($"The Jellyfin server could not be started.\n\n{ex.Message}");
        }
    }

    private void OnOutputReceived(string line)
    {
        _logWindow.AddLine(line);

        if (ServerSettings.GetConfigDirectory(line) is { } configDirectory)
        {
            _configDirectory = configDirectory;
        }
        else if (line.Contains(StartupCompleteMessage, StringComparison.Ordinal))
        {
            _uiContext.Post(_ => OnServerReady(), null);
        }
    }

    private void OnServerReady()
    {
        if (_isExiting || !_server.IsRunning)
        {
            return;
        }

        SetStatus("Running");
        _isReady = true;
        _clientWindow?.OnServerReady(ServerSettings.GetUrl(_configDirectory));

        // The browser is opened once there is something to show in it, even if the splash was closed meanwhile
        if (_splashWindow is not null)
        {
            CloseSplash();
            OpenApp();
            return;
        }

        // Only the first time, as the server is also ready again after each restart from the dashboard
        if (!_hasOpenedOnLaunch)
        {
            _hasOpenedOnLaunch = true;
            OpenApp();
        }
    }

    private void OnServerExited()
    {
        // It can be stopped from the dashboard too, or fail. The icon stays so it can be started again.
        if (!_isExiting && !_server.IsRunning)
        {
            _isReady = false;
            SetStatus("Stopped");
            CloseSplash();
            _clientWindow?.OnServerStopped();
            ShowBalloon("The Jellyfin server has stopped. Click to see the logs.", ToolTipIcon.Warning, _logWindow.ShowInFront);
        }
    }

    private void SetStatus(string status)
    {
        _statusItem.Text = $"{AppName}: {status}";
        _notifyIcon.Text = $"{AppName}: {status}";
    }

    private void UpdateMenu()
    {
        var isRunning = _server.IsRunning;
        _openItem.Enabled = isRunning && !_isExiting;
        _browserItem.Enabled = isRunning && !_isExiting;
        _startItem.Visible = !isRunning;
        _startItem.Enabled = !_isExiting;
        _exitItem.Enabled = !_isExiting;
        _logItem.Text = _logWindow.Visible ? "Hide console" : "Open console";
        _navigationButtonsItem.Checked = _settings.ShowNavigationButtons;
        _startupItem.Checked = WindowsStartup.IsEnabled();
    }

    private void ShowBalloon(string text, ToolTipIcon icon, Action? clicked)
    {
        _balloonClicked = clicked;
        _notifyIcon.ShowBalloonTip(5000, AppName, text, icon);
    }

    /// <summary>
    /// Opens Jellyfin in the app window, or in the user's browser when the window cannot be used. While the
    /// server is not running there is nothing to open, so the console is shown instead, where the user can see why.
    /// </summary>
    private void OpenApp()
    {
        if (_isExiting)
        {
            return;
        }

        if (!_server.IsRunning)
        {
            _logWindow.ShowInFront();
            return;
        }

        if (!_useBrowser && !ClientWindow.IsRuntimeAvailable())
        {
            _useBrowser = true;
            ShowBalloon(
                "The Microsoft Edge WebView2 Runtime is not installed, so Jellyfin opens in your browser. Click to get it.",
                ToolTipIcon.Info,
                () => OpenUrl(new Uri("https://go.microsoft.com/fwlink/p/?LinkId=2124703")));
        }

        if (_useBrowser)
        {
            if (_isReady)
            {
                OpenInBrowser();
            }
            else
            {
                ShowSplash();
            }

            return;
        }

        GetClientWindow().ShowInFront();
    }

    private ClientWindow GetClientWindow()
    {
        if (_clientWindow is null || _clientWindow.IsDisposed)
        {
            _clientWindow = new ClientWindow(_icon)
            {
                Failed = OnClientWindowFailed,
                ShowNavigationBar = _settings.ShowNavigationButtons
            };
            if (_isReady)
            {
                _clientWindow.OnServerReady(ServerSettings.GetUrl(_configDirectory));
            }
            else if (_server.IsRunning)
            {
                _clientWindow.OnServerStarting();
            }
            else
            {
                _clientWindow.OnServerStopped();
            }
        }

        return _clientWindow;
    }

    private void OnClientWindowFailed(string reason)
    {
        _useBrowser = true;

        // Closed after the window is done reporting the failure
        var window = _clientWindow;
        _clientWindow = null;
        _uiContext.Post(_ => window?.CloseForExit(), null);

        ShowError(reason);
        if (_isReady)
        {
            OpenInBrowser();
        }
        else if (_server.IsRunning)
        {
            ShowSplash();
        }
    }

    private void ShowSplash()
    {
        if (_splashWindow is null || _splashWindow.IsDisposed)
        {
            _splashWindow = new SplashWindow(_icon);
        }

        _splashWindow.ShowInFront();
    }

    private void CloseSplash()
    {
        var splash = _splashWindow;
        _splashWindow = null;
        splash?.Close();
        splash?.Dispose();
    }

    private void OpenInBrowser() => OpenUrl(ServerSettings.GetUrl(_configDirectory));

    private static void OpenUrl(Uri url)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            ShowError($"The browser could not be opened.\n\n{ex.Message}");
        }
    }

    private void ToggleLogWindow()
    {
        if (_logWindow.Visible)
        {
            _logWindow.Hide();
        }
        else
        {
            _logWindow.ShowInFront();
        }
    }

    private void KeepOpenOnSettingClick(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked
            && _settingsItem.DropDown.Visible
            && _settingsItem.DropDown.Bounds.Contains(Cursor.Position))
        {
            e.Cancel = true;
        }
    }

    private void ToggleNavigationButtons()
    {
        _settings.ShowNavigationButtons = !_settings.ShowNavigationButtons;
        _navigationButtonsItem.Checked = _settings.ShowNavigationButtons;
        if (_clientWindow is { IsDisposed: false })
        {
            _clientWindow.ShowNavigationBar = _settings.ShowNavigationButtons;
        }

        if (!_settings.Save(AppPaths.SettingsFile))
        {
            ShowError("The setting applies now, but it could not be saved for the next time Jellyfin starts.");
        }
    }

    private void ToggleStartup()
    {
        try
        {
            WindowsStartup.SetEnabled(!WindowsStartup.IsEnabled());
            _startupItem.Checked = WindowsStartup.IsEnabled();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            ShowError($"The setting could not be changed.\n\n{ex.Message}");
        }
    }

    private async Task ExitAsync()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        SetStatus("Stopping");
        try
        {
            await _server.StopAsync(_stopTimeout).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowError($"The Jellyfin server could not be stopped.\n\n{ex.Message}");
        }

        CloseSplash();
        _clientWindow?.CloseForExit();
        ExitThread();
    }

    private void OnSessionEnding()
    {
        // Windows ends this app as soon as this returns, so the server has to be stopped by then
        _isExiting = true;
        Task.Run(() => _server.StopAsync(_stopTimeout)).Wait(_stopTimeout);
        CloseSplash();
        _clientWindow?.CloseForExit();
        ExitThread();
    }
}
