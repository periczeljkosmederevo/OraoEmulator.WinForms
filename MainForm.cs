using OraoEmulator.WinForms.Emulation;

namespace OraoEmulator.WinForms;

public partial class MainForm : Form
{
    private readonly OraoMachine _machine = new();
    private readonly Bitmap _screenBitmap = new(OraoVideoRenderer.Width, OraoVideoRenderer.Height);
    private readonly HashSet<Keys> _pressedKeys = [];
    private readonly System.Windows.Forms.Timer _tickTimer;

    private readonly OraoScreenControl _screenControl;
    private readonly Label _statusLabel;

    public MainForm()
    {
        Text = "ORAO Emulator — C# WinForms (.NET 10)";
        BackColor = Color.Black;
        ForeColor = Color.FromArgb(225, 225, 225);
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
            BackColor = Color.Black,
            WrapContents = false
        };

        var btnLoadRom = new NonSelectableButton { Text = "Učitaj ROM/CRT...", Width = 130, Height = 28 };
        var btnWarmReset = new NonSelectableButton { Text = "Warm Reset", Width = 100, Height = 28 };
        var btnColdReset = new NonSelectableButton { Text = "Cold Reset", Width = 100, Height = 28 };
        _statusLabel = new Label
        {
            Text = "EPROM nije učitan",
            AutoSize = true,
            BackColor = Color.Black,
            ForeColor = Color.FromArgb(180, 180, 180),
            Padding = new Padding(10, 6, 0, 0)
        };

        btnLoadRom.Click += (_, _) =>
        {
            LoadRomOrCrtDialog();
            _screenControl.Focus();
        };

        btnWarmReset.Click += (_, _) =>
        {
            _machine.WarmReset();
            _screenControl.Focus();
        };

        btnColdReset.Click += (_, _) =>
        {
            _machine.ColdReset();
            _screenControl.Focus();
        };

        topPanel.Controls.AddRange([btnLoadRom, btnWarmReset, btnColdReset, _statusLabel]);

        _screenControl = new OraoScreenControl
        {
            Location = new Point(24, 56),
            Size = new Size(512, 512)
        };
        _screenControl.SetFrameBuffer(_screenBitmap);
        _screenControl.MouseDown += (_, _) => _screenControl.Focus();

        Controls.Add(topPanel);
        Controls.Add(_screenControl);

        LoadInitialEpromFiles();

        _tickTimer = new System.Windows.Forms.Timer { Interval = 20 }; // ~50 Hz osvežavanje
        _tickTimer.Tick += OnTimerTick;
        _tickTimer.Start();

        Load += (_, _) => _screenControl.Focus();
        Deactivate += (_, _) => _pressedKeys.Clear();
    }

    private void LoadInitialEpromFiles()
    {
        string epromDir = Path.Combine(AppContext.BaseDirectory, "EPROM");
        string crt13 = Path.Combine(epromDir, "CRT13.ROM");
        string bas13 = Path.Combine(epromDir, "BAS13.ROM");
        string defaultRom = Path.Combine(AppContext.BaseDirectory, "ORAO13.ROM");

        if (File.Exists(crt13) && File.Exists(bas13))
        {
            _machine.LoadRom(bas13, OraoMemoryMap.RomC000Start, resetAfterLoad: false);
            _machine.LoadRom(crt13, OraoMemoryMap.RomE000Start, resetAfterLoad: true);
            UpdateStatusLabel();
            return;
        }

        if (File.Exists(defaultRom))
        {
            _machine.LoadRom(defaultRom);
            UpdateStatusLabel();
            return;
        }

        if (File.Exists(crt13))
        {
            _machine.LoadRom(crt13, OraoMemoryMap.RomE000Start);
            UpdateStatusLabel();
        }
    }

    private void LoadRomOrCrtDialog()
    {
        string epromDir = Path.Combine(AppContext.BaseDirectory, "EPROM");
        string initialDir = Directory.Exists(epromDir) ? epromDir : AppContext.BaseDirectory;

        using var dialog = new OpenFileDialog
        {
            Title = "Izaberi jedan ili oba 8KB ROM/CRT fajla (BAS + CRT) ili 16KB ROM",
            InitialDirectory = initialDir,
            Multiselect = true,
            Filter = "Orao ROM/CRT fajlovi (*.rom;*.bin)|*.rom;*.bin|Svi fajlovi (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string[] files = dialog.FileNames;
        for (int i = 0; i < files.Length; i++)
        {
            bool isLast = i == files.Length - 1;
            _machine.LoadRom(files[i], loadAddress: null, resetAfterLoad: isLast);
        }

        UpdateStatusLabel();
    }

    private void UpdateStatusLabel()
    {
        var map = _machine.MemoryMap;
        if (map.IsRomC000Loaded && map.IsRomE000Loaded)
        {
            _statusLabel.Text = map.RomC000Name == map.RomE000Name
                ? $"ROM: {map.RomC000Name} ($C000-$FFFF)"
                : $"ROM: {map.RomC000Name} + {map.RomE000Name}";
        }
        else if (map.IsRomC000Loaded)
        {
            _statusLabel.Text = $"ROM $C000: {map.RomC000Name} (nedostaje CRT $E000)";
        }
        else if (map.IsRomE000Loaded)
        {
            _statusLabel.Text = $"ROM $E000: {map.RomE000Name} (nedostaje BAS $C000)";
        }
        else
        {
            _statusLabel.Text = "EPROM nije učitan";
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _machine.UpdateKeyboardState(_pressedKeys.Contains);

        // Približno 1 MHz kroz 50 Hz tikove -> ~20.000 ciklusa po tiku
        _machine.StepCycles(20_000);

        OraoVideoRenderer.Render(
            _machine.Memory.AsSpan(OraoMachine.VideoRamStart, OraoMachine.VideoRamLength),
            _screenBitmap,
            Color.White,
            Color.Black);

        _screenControl.Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys key = NormalizeKey(keyData & Keys.KeyCode);
        if (key is Keys.Return or Keys.Space or Keys.Tab or Keys.Back or
            Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            _pressedKeys.Add(key);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        _pressedKeys.Add(NormalizeKey(e.KeyCode));
        e.Handled = true;
        e.SuppressKeyPress = true;
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _pressedKeys.Remove(NormalizeKey(e.KeyCode));
        e.Handled = true;
        base.OnKeyUp(e);
    }

    private static Keys NormalizeKey(Keys key) => key switch
    {
        Keys.ShiftKey => Keys.LShiftKey,
        Keys.ControlKey => Keys.LControlKey,
        _ => key
    };

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tickTimer.Stop();
        _tickTimer.Dispose();
        _screenBitmap.Dispose();
        base.OnFormClosed(e);
    }
}