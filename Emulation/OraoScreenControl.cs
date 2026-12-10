using System.Drawing.Drawing2D;

namespace OraoEmulator.WinForms;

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