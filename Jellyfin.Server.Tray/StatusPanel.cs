using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Shows the Jellyfin logo with a title and a message in the middle. While <see cref="IsPulsing"/> is set,
/// the logo fades in and out to show that Jellyfin is still starting.
/// </summary>
internal sealed class StatusPanel : Panel
{
    private const int LogoSize = 112;
    private const int LogoGap = 28;
    private const int MessageGap = 8;

    private readonly Font _titleFont = new("Segoe UI", 16f);
    private readonly Font _messageFont = new("Segoe UI", 10f);
    private readonly Bitmap? _logo;
    private readonly Timer _timer = new() { Interval = 33 };
    private readonly Stopwatch _pulseTime = new();
    private readonly ImageAttributes _logoAttributes = new();
    private readonly ColorMatrix _logoMatrix = new();
    private string _title = string.Empty;
    private string _message = string.Empty;
    private bool _isPulsing;
    private Rectangle _logoBounds;

    /// <summary>
    /// Initializes a new instance of the <see cref="StatusPanel"/> class.
    /// </summary>
    /// <param name="icon">The icon whose largest picture is the logo.</param>
    public StatusPanel(Icon icon)
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        _logo = GetLogo(icon);
        _timer.Tick += (_, _) => Invalidate(_logoBounds);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the logo fades in and out.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsPulsing
    {
        get => _isPulsing;
        set
        {
            if (_isPulsing == value)
            {
                return;
            }

            _isPulsing = value;
            _pulseTime.Restart();
            UpdateTimer();
            Invalidate();
        }
    }

    /// <summary>
    /// Sets the title and the message under the logo.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The message.</param>
    public void SetText(string title, string message)
    {
        _title = title;
        _message = message;
        Invalidate();
    }

    /// <inheritdoc />
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateTimer();
    }

    /// <inheritdoc />
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateTimer();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var scale = DeviceDpi / 96f;
        var logoSize = _logo is null ? 0 : (int)(LogoSize * scale);
        var logoGap = _logo is null ? 0 : (int)(LogoGap * scale);
        var messageGap = (int)(MessageGap * scale);
        var titleSize = TextRenderer.MeasureText(e.Graphics, _title, _titleFont);
        var messageSize = TextRenderer.MeasureText(e.Graphics, _message, _messageFont);
        var top = (ClientSize.Height - logoSize - logoGap - titleSize.Height - messageGap - messageSize.Height) / 2;

        if (_logo is not null)
        {
            _logoBounds = new Rectangle((ClientSize.Width - logoSize) / 2, top, logoSize, logoSize);
            _logoMatrix.Matrix33 = _isPulsing ? (float)Pulse.GetOpacity(_pulseTime.Elapsed) : 1f;
            _logoAttributes.SetColorMatrix(_logoMatrix);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(_logo, _logoBounds, 0, 0, _logo.Width, _logo.Height, GraphicsUnit.Pixel, _logoAttributes);
            top += logoSize + logoGap;
        }

        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(e.Graphics, _title, _titleFont, new Rectangle(0, top, ClientSize.Width, titleSize.Height), Color.FromArgb(221, 221, 221), flags);
        TextRenderer.DrawText(e.Graphics, _message, _messageFont, new Rectangle(0, top + titleSize.Height + messageGap, ClientSize.Width, messageSize.Height), Color.FromArgb(153, 153, 153), flags);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _logo?.Dispose();
            _logoAttributes.Dispose();
            _titleFont.Dispose();
            _messageFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Bitmap? GetLogo(Icon icon)
    {
        try
        {
            // The largest picture in the icon, which Windows scales down well
            using var large = new Icon(icon, new Size(256, 256));
            return large.ToBitmap();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // Only runs while the logo is pulsing on screen
    private void UpdateTimer() => _timer.Enabled = _isPulsing && Visible && IsHandleCreated && _logo is not null;
}
