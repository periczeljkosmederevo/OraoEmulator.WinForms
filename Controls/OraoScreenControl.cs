using System.Drawing.Drawing2D;

namespace OraoEmulator.WinForms.Controls;

public sealed class OraoScreenControl : Control
{
    private Bitmap? _frameBuffer;

    public OraoScreenControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        DoubleBuffered = true;
        BackColor = Color.Black;
        TabStop = true;
    }

    public void SetFrameBuffer(Bitmap frameBuffer)
    {
        _frameBuffer = frameBuffer;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        return key switch
        {
            Keys.Return or Keys.Space or Keys.Tab or
            Keys.Up or Keys.Down or Keys.Left or Keys.Right or
            Keys.Back or Keys.Escape => true,
            _ => base.IsInputKey(keyData)
        };
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Namerno prazno da ne bi bilo brisanja pozadine i flikera
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Color.Black);

        if (_frameBuffer is null)
            return;

        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingMode = CompositingMode.SourceCopy;

        int side = Math.Min(ClientSize.Width, ClientSize.Height);
        if (side <= 0)
            return;

        int x = (ClientSize.Width - side) / 2;
        int y = (ClientSize.Height - side) / 2;
        g.DrawImage(_frameBuffer, new Rectangle(x, y, side, side));
    }
}

public sealed class NonSelectableButton : Button
{
    public NonSelectableButton()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        FlatStyle = FlatStyle.Flat;
        BackColor = Color.FromArgb(18, 18, 18);
        ForeColor = Color.FromArgb(225, 225, 225);
        FlatAppearance.BorderColor = Color.FromArgb(55, 55, 55);
        FlatAppearance.BorderSize = 1;
        FlatAppearance.MouseOverBackColor = Color.FromArgb(36, 36, 36);
        FlatAppearance.MouseDownBackColor = Color.FromArgb(52, 52, 52);
        Cursor = Cursors.Hand;
    }
}

public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Color.FromArgb(230, 230, 230) : Color.FromArgb(120, 120, 120);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Color.FromArgb(210, 210, 210);
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics;
        var rect = e.ImageRectangle;
        using var pen = new Pen(Color.White, 2f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLines(pen, [
            new Point(rect.Left + 3, rect.Top + rect.Height / 2),
            new Point(rect.Left + rect.Width / 2 - 1, rect.Bottom - 4),
            new Point(rect.Right - 3, rect.Top + 4)
        ]);
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(18, 18, 18);
        private static readonly Color Hover = Color.FromArgb(42, 42, 42);
        private static readonly Color Border = Color.FromArgb(60, 60, 60);

        public override Color ToolStripDropDownBackground => Bg;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Border;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Bg;
        public override Color CheckBackground => Color.FromArgb(35, 35, 35);
        public override Color CheckSelectedBackground => Hover;
    }
}