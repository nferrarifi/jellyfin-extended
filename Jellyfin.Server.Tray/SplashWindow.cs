using System.Drawing;
using System.Windows.Forms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// A small window with the pulsing logo, shown while Jellyfin is starting when it opens in the user's browser
/// instead of the app window. It is closed once the browser is opened.
/// </summary>
internal sealed class SplashWindow : Form
{
    private readonly StatusPanel _panel;

    /// <summary>
    /// Initializes a new instance of the <see cref="SplashWindow"/> class.
    /// </summary>
    /// <param name="icon">The icon of the window, whose largest picture is the logo.</param>
    public SplashWindow(Icon icon)
    {
        Text = "Jellyfin";
        Icon = icon;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(16, 16, 16);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(420, 320);

        _panel = new StatusPanel(icon) { Dock = DockStyle.Fill, BackColor = BackColor, IsPulsing = true };
        _panel.SetText("Jellyfin is starting", "It opens in your browser as soon as it is ready.");
        Controls.Add(_panel);
    }

    /// <summary>
    /// Shows the window and brings it to the front.
    /// </summary>
    public void ShowInFront()
    {
        Show();
        Activate();
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _panel.Dispose();
        }

        base.Dispose(disposing);
    }
}
