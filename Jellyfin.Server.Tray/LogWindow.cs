using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// Shows the server's output, like the terminal would. Closing or minimizing it only hides it.
/// </summary>
internal sealed partial class LogWindow : Form
{
    private const int MaxLines = 5000;
    private const int WmSetRedraw = 0x000B;
    private const int WmQueryEndSession = 0x0011;
    private const int WmEndSession = 0x0016;
    private const int EmLineScroll = 0x00B6;
    private const int EmGetFirstVisibleLine = 0x00CE;

    private readonly LogBuffer _buffer = new(MaxLines);
    private readonly RichTextBox _text;
    private readonly Timer _timer;
    private int _shownLines;

    /// <summary>
    /// Initializes a new instance of the <see cref="LogWindow"/> class.
    /// </summary>
    /// <param name="icon">The icon of the window.</param>
    public LogWindow(Icon icon)
    {
        Text = "Jellyfin Server";
        Icon = icon;
        ClientSize = new Size(1000, 560);
        StartPosition = FormStartPosition.CenterScreen;

        _text = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            WordWrap = false,
            DetectUrls = false,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(12, 12, 12),
            ForeColor = Color.FromArgb(204, 204, 204),
            Font = new Font("Consolas", 9.75f)
        };
        Controls.Add(_text);

        // Adding the lines in groups keeps the window responsive when there are many at once
        _timer = new Timer { Interval = 200 };
        _timer.Tick += (_, _) => ShowNewLines();
    }

    /// <summary>
    /// Gets or sets the action called when Windows is shutting down or the user is signing out.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action? SessionEnding { get; set; }

    /// <summary>
    /// Adds a line. This can be called from any thread.
    /// </summary>
    /// <param name="line">The line.</param>
    public void AddLine(string line) => _buffer.Add(line);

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

    /// <inheritdoc />
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        // Nothing is drawn while the window is hidden, so it catches up when it is shown
        _timer.Enabled = Visible;
        if (Visible)
        {
            ShowAllLines();
        }
    }

    /// <inheritdoc />
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible && WindowState == FormWindowState.Minimized)
        {
            // Restored first, so it does not come back minimized
            WindowState = FormWindowState.Normal;
            Hide();
        }
    }

    /// <inheritdoc />
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Also when it is closed by another program, as the window cannot be shown again once it is really closed
        e.Cancel = true;
        Hide();
        base.OnFormClosing(e);
    }

    /// <inheritdoc />
    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WmQueryEndSession:
                // Windows asks whether it can shut down. This would be refused by default, as the window cannot
                // be closed. Nothing is stopped yet, because another app can still refuse.
                m.Result = 1;
                break;
            case WmEndSession:
                if (m.WParam != 0)
                {
                    SessionEnding?.Invoke();
                }

                m.Result = 0;
                break;
            default:
                base.WndProc(ref m);
                break;
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _text.Dispose();
        }

        base.Dispose(disposing);
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private static string ToText(string[] lines)
        => lines.Length == 0 ? string.Empty : string.Join('\n', lines) + '\n';

    private void ShowAllLines()
    {
        var lines = _buffer.ReadAll();
        _shownLines = lines.Length;
        _text.Text = ToText(lines);
        ScrollToEnd();
    }

    private void ShowNewLines()
    {
        var isAtEnd = _text.SelectionLength == 0
            && _text.GetPositionFromCharIndex(_text.TextLength).Y <= _text.ClientSize.Height;
        if (isAtEnd && _shownLines > MaxLines * 2)
        {
            // Drops the lines that are too old to keep
            ShowAllLines();
            return;
        }

        var lines = _buffer.ReadNew();
        if (lines.Length == 0)
        {
            return;
        }

        _shownLines += lines.Length;

        // Adding text moves the selection and can scroll, which would get in the way of reading or copying
        var selectionStart = _text.SelectionStart;
        var selectionLength = _text.SelectionLength;
        var firstLine = GetFirstVisibleLine();

        _ = SendMessage(_text.Handle, WmSetRedraw, 0, 0);
        _text.AppendText(ToText(lines));
        if (isAtEnd)
        {
            ScrollToEnd();
        }
        else
        {
            _text.Select(selectionStart, selectionLength);
            _ = SendMessage(_text.Handle, EmLineScroll, 0, firstLine - GetFirstVisibleLine());
        }

        _ = SendMessage(_text.Handle, WmSetRedraw, 1, 0);
        _text.Invalidate();
    }

    private int GetFirstVisibleLine() => (int)SendMessage(_text.Handle, EmGetFirstVisibleLine, 0, 0);

    private void ScrollToEnd()
    {
        _text.Select(_text.TextLength, 0);
        _text.ScrollToCaret();
    }
}
