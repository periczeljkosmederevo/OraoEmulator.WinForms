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
        Text = "ORAO Emulator — C# WinForms (.NET 10)";
        ClientSize = new Size(560, 610);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        KeyPreview = true;
        DoubleBuffered = true;

        var topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(8, 8, 8, 4),
            BackColor = Color.FromArgb(240, 240, 240)
        };

        var btnLoadRom = new Button { Text = "Učitaj ROM/CRT...", Width = 125, Height = 28 };
        var btnWarmReset = new Button { Text = "Warm Reset", Width = 100, Height = 28 };
        var btnColdReset = new Button { Text = "Cold Reset", Width = 100, Height = 28 };
        _statusLabel = new Label
        {
            Text = "EPROM nije učitan",
            AutoSize = true,
            Padding = new Padding(10, 6, 0, 0)
        };

        btnLoadRom.Click += (_, _) =>
        {
            LoadRomOrCrtDialog();
            Focus();
        };

        btnWarmReset.Click += (_, _) =>
        {
            _machine.WarmReset();
            Focus();
        };

        btnColdReset.Click += (_, _) =>
        {
            _machine.ColdReset();
            Focus();
        };

        topPanel.Controls.AddRange([btnLoadRom, btnWarmReset, btnColdReset, _statusLabel]);

        _screenPanel = new Panel
        {
            Location = new Point(24, 56),
            Size = new Size(512, 512),
            BackColor = Color.Black
        };
        _screenPanel.Paint += OnScreenPanelPaint;
        _screenPanel.MouseDown += (_, _) => Focus();

        Controls.Add(topPanel);
        Controls.Add(_screenPanel);

        LoadInitialEpromFiles();

        _tickTimer = new System.Windows.Forms.Timer { Interval = 20 }; // ~50 Hz osvežavanje
        _tickTimer.Tick += OnTimerTick;
        _tickTimer.Start();
    }

    private void LoadInitialEpromFiles()
    {
        string epromDir = Path.Combine(AppContext.BaseDirectory, "EPROM");
        string crt13 = Path.Combine(epromDir, "CRT13.ROM");
        string bas13 = Path.Combine(epromDir, "BAS13.ROM");
        string defaultRom = Path.Combine(AppContext.BaseDirectory, "ORAO13.ROM");

        if (File.Exists(crt13))
        {
            _machine.LoadCrt(crt13);
        }

        if (File.Exists(bas13))
        {
            LoadRomWithAutoAddress(bas13);
            return;
        }

        if (File.Exists(defaultRom))
        {
            LoadRomWithAutoAddress(defaultRom);
        }
    }

    private void LoadRomOrCrtDialog()
    {
        string epromDir = Path.Combine(AppContext.BaseDirectory, "EPROM");
        string initialDir = Directory.Exists(epromDir) ? epromDir : AppContext.BaseDirectory;

        using var dialog = new OpenFileDialog
        {
            Title = "Izaberi ROM ili CRT fajl za računar Orao",
            InitialDirectory = initialDir,
            Filter = "Orao ROM/CRT fajlovi (*.rom;*.bin)|*.rom;*.bin|Svi fajlovi (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string fileName = Path.GetFileName(dialog.FileName);
        if (fileName.StartsWith("CRT", StringComparison.OrdinalIgnoreCase))
        {
            _machine.LoadCrt(dialog.FileName);
            _statusLabel.Text = $"CRT učitan: {fileName} ({_machine.CrtData.Length} B)";
        }
        else
        {
            LoadRomWithAutoAddress(dialog.FileName);
        }
    }

    private void LoadRomWithAutoAddress(string filePath)
    {
        long len = new FileInfo(filePath).Length;
        ushort loadAddr = len <= 0x2000 ? (ushort)0xE000 : (ushort)0xC000;

        _machine.LoadRom(filePath, loadAddr);
        _statusLabel.Text = $"ROM: {Path.GetFileName(filePath)} (${loadAddr:X4})";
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