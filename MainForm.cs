using System.Drawing.Drawing2D;
using OraoEmulator.WinForms.Emulation;

namespace OraoEmulator.WinForms;

public partial class MainForm : Form
{
    private readonly OraoMachine _machine = new();
    private readonly Bitmap _screenBitmap = new(OraoVideoRenderer.Width, OraoVideoRenderer.Height);
    private readonly HashSet<Keys> _pressedKeys = [];
    private readonly System.Windows.Forms.Timer _tickTimer;

    private readonly Panel _screenPanel;
    private readonly Label _statusLabel;

    public MainForm()
    {
        Text = "ORAO Emulator — C# WinForms (Start)";
        ClientSize = new Size(560, 610);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        KeyPreview = true;

        var topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(8, 8, 8, 4),
            BackColor = Color.FromArgb(240, 240, 240)
        };

        var btnLoadRom = new Button { Text = "Učitaj ROM...", Width = 110, Height = 28 };
        var btnWarmReset = new Button { Text = "Warm Reset", Width = 100, Height = 28 };
        var btnColdReset = new Button { Text = "Cold Reset", Width = 100, Height = 28 };
        _statusLabel = new Label
        {
            Text = "ROM nije učitan",
            AutoSize = true,
            Padding = new Padding(10, 6, 0, 0)
        };

        btnLoadRom.Click += (_, _) => LoadRomDialog();
        btnWarmReset.Click += (_, _) => _machine.WarmReset();
        btnColdReset.Click += (_, _) => _machine.ColdReset();

        topPanel.Controls.AddRange([btnLoadRom, btnWarmReset, btnColdReset, _statusLabel]);

        _screenPanel = new Panel
        {
            Location = new Point(24, 56),
            Size = new Size(512, 512),
            BackColor = Color.Black
        };
        _screenPanel.Paint += OnScreenPanelPaint;

        Controls.Add(topPanel);
        Controls.Add(_screenPanel);

        // Automatski pokušaj učitavanja ORAO13.ROM ako postoji pored .exe fajla
        string defaultRom = Path.Combine(AppContext.BaseDirectory, "ORAO13.ROM");
        if (File.Exists(defaultRom))
        {
            _machine.LoadRom(defaultRom, 0xC000);
            _statusLabel.Text = "Učitan: ORAO13.ROM ($C000)";
        }

        _tickTimer = new System.Windows.Forms.Timer { Interval = 20 }; // ~50 Hz osvežavanje
        _tickTimer.Tick += OnTimerTick;
        _tickTimer.Start();
    }

    private void LoadRomDialog()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Izaberi ROM fajl za računar Orao",
            Filter = "ROM fajlovi (*.rom;*.bin)|*.rom;*.bin|Svi fajlovi (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            // Za 16KB ROM (0x4000) standardno ide na 0xC000; ako je manji (npr. 8KB/4KB), prilagodi po potrebi
            long len = new FileInfo(dialog.FileName).Length;
            ushort loadAddr = len <= 0x2000 ? (ushort)0xE000 : (ushort)0xC000;

            _machine.LoadRom(dialog.FileName, loadAddr);
            _statusLabel.Text = $"Učitan: {Path.GetFileName(dialog.FileName)} (${loadAddr:X4})";
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _machine.UpdateKeyboardState(k => _pressedKeys.Contains(k));

        // Približno 1 MHz kroz 50 Hz tikove -> ~20.000 ciklusa po tiku
        _machine.StepCycles(20_000);

        OraoVideoRenderer.Render(
            _machine.Memory.AsSpan(OraoMachine.VideoRamStart, OraoMachine.VideoRamLength),
            _screenBitmap,
            Color.White,
            Color.Black);

        _screenPanel.Invalidate();
    }

    private void OnScreenPanelPaint(object? sender, PaintEventArgs e)
    {
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(_screenBitmap, new Rectangle(0, 0, _screenPanel.Width, _screenPanel.Height));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        _pressedKeys.Add(e.KeyCode);
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _pressedKeys.Remove(e.KeyCode);
        base.OnKeyUp(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tickTimer.Stop();
        _tickTimer.Dispose();
        _screenBitmap.Dispose();
        base.OnFormClosed(e);
    }
}