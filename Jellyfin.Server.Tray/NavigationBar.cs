using System;
using System.Drawing;
using System.Windows.Forms;

namespace Jellyfin.Server.Tray;

/// <summary>
/// The bar above the web client with the back, forward, reload and home buttons, in the client's dark colors.
/// </summary>
internal sealed class NavigationBar : ToolStrip
{
    private static readonly Color _background = Color.FromArgb(32, 32, 32);
    private static readonly Color _hover = Color.FromArgb(56, 56, 56);
    private static readonly Color _pressed = Color.FromArgb(72, 72, 72);
    private static readonly Color _text = Color.FromArgb(230, 230, 230);
    private static readonly Color _disabledText = Color.FromArgb(100, 100, 100);

    private readonly Font _iconFont;

    /// <summary>
    /// Initializes a new instance of the <see cref="NavigationBar"/> class.
    /// </summary>
    public NavigationBar()
    {
        Dock = DockStyle.Top;
        GripStyle = ToolStripGripStyle.Hidden;
        Padding = new Padding(6, 3, 6, 3);
        BackColor = _background;
        CanOverflow = false;
        ShowItemToolTips = true;
        Renderer = new DarkRenderer();

        // The icons of Windows 11, or else of Windows 10. Both come with Windows.
        var iconFont = CreateIconFont("Segoe Fluent Icons") ?? CreateIconFont("Segoe MDL2 Assets");
        var hasIcons = iconFont is not null;
        _iconFont = iconFont ?? new Font(Font.FontFamily, 10f, FontStyle.Bold);

        BackButton = CreateButton(hasIcons ? "" : "<", "Back (Alt+Left)");
        ForwardButton = CreateButton(hasIcons ? "" : ">", "Forward (Alt+Right)");
        ReloadButton = CreateButton(hasIcons ? "" : "R", "Reload (F5)");
        HomeButton = CreateButton(hasIcons ? "" : "H", "Home");
        Items.AddRange([BackButton, ForwardButton, ReloadButton, HomeButton]);
    }

    /// <summary>
    /// Gets the back button.
    /// </summary>
    public ToolStripButton BackButton { get; }

    /// <summary>
    /// Gets the forward button.
    /// </summary>
    public ToolStripButton ForwardButton { get; }

    /// <summary>
    /// Gets the reload button.
    /// </summary>
    public ToolStripButton ReloadButton { get; }

    /// <summary>
    /// Gets the home button.
    /// </summary>
    public ToolStripButton HomeButton { get; }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Font? CreateIconFont(string name)
    {
        var font = new Font(name, 11f);

        // Windows uses another font when the one asked for is not installed
        if (font.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return font;
        }

        font.Dispose();
        return null;
    }

    private ToolStripButton CreateButton(string icon, string toolTip)
        => new(icon)
        {
            Font = _iconFont,
            ToolTipText = toolTip,
            AutoSize = false,
            Size = new Size(36, 30),
            Margin = new Padding(0, 0, 2, 0),
            DisplayStyle = ToolStripItemDisplayStyle.Text
        };

    /// <summary>
    /// Draws the bar flat and dark, without the border and gradients of the standard look.
    /// </summary>
    private sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer()
            : base(new DarkColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // No border
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _text : _disabledText;
            base.OnRenderItemText(e);
        }
    }

    private sealed class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => _background;

        public override Color ToolStripGradientMiddle => _background;

        public override Color ToolStripGradientEnd => _background;

        public override Color ButtonSelectedHighlight => _hover;

        public override Color ButtonSelectedGradientBegin => _hover;

        public override Color ButtonSelectedGradientMiddle => _hover;

        public override Color ButtonSelectedGradientEnd => _hover;

        public override Color ButtonSelectedBorder => _hover;

        public override Color ButtonPressedGradientBegin => _pressed;

        public override Color ButtonPressedGradientMiddle => _pressed;

        public override Color ButtonPressedGradientEnd => _pressed;

        public override Color ButtonPressedBorder => _pressed;
    }
}
