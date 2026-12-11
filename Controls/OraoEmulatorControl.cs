using OraoEmulator.WinForms.Controls;
using OraoEmulator.WinForms.Emulation;
using OraoEmulator.WinForms.IO;
using System.Diagnostics;

namespace OraoEmulator.WinForms;

public sealed class OraoEmulatorControl : UserControl
{
    private readonly OraoMachine _machine = new();
    private readonly Bitmap _screenBitmap = new(OraoVideoRenderer.Width, OraoVideoRenderer.Height);
    private readonly HashSet<Keys> _pressedKeys = [];
    private readonly System.Windows.Forms.Timer _tickTimer;
    private readonly Stopwatch _frameClock = Stopwatch.StartNew();

    private readonly Panel _topPanel;
    private readonly Panel _screenHost;
    private readonly NonSelectableButton _btnSettings;
    private readonly ContextMenuStrip _settingsMenu;
    private readonly OraoScreenControl _screenControl;

    private readonly ToolStripMenuItem _miZoom1x;
    private readonly ToolStripMenuItem _miZoom2x;
    private readonly ToolStripMenuItem _miZoom3x;
    private readonly ToolStripMenuItem _miZoomFit;

    private readonly ToolStripMenuItem _miColorWhite;
    private readonly ToolStripMenuItem _miColorGreen;
    private readonly ToolStripMenuItem _miColorAmber;
    private readonly ToolStripMenuItem _miColorCyan;
    private readonly ToolStripMenuItem _miColorCustom;

    private readonly ToolStripMenuItem _miSpeed100;
    private readonly ToolStripMenuItem _miSpeed200;
    private readonly ToolStripMenuItem _miSpeed500;
    private readonly ToolStripMenuItem _miSpeed1000;
    private readonly ToolStripMenuItem _miSpeedMax;

    private readonly ToolStripMenuItem _miRom13;
    private readonly ToolStripMenuItem _miRom103;
    private readonly ToolStripMenuItem _miRom102;
    private readonly ToolStripMenuItem _miSoundEnabled;

    private readonly ToolStripMenuItem _miTapePlay;
    private readonly ToolStripMenuItem _miTapeStop;
    private readonly ToolStripMenuItem _miTapeRewind;
    private readonly ToolStripMenuItem _miTapeTurbo;

    private int _screenScale = 0; // 0 = Auto-fit (popuni dostupan prostor)
    private Color _screenColor = Color.White;
    private double _cpuSpeedFactor = 1.0;
    private bool _tapeTurbo = true;
    private bool _paused;

    private readonly Panel _tapeProgressBar;
    private readonly Label _lblTapeStatus;

    public event Action<string>? StatusTitleChanged;
    public event Action<int>? ScaleRequested;

    public OraoMachine Machine => _machine;

    public OraoEmulatorControl()
    {
        BackColor = Color.Black;
        ForeColor = Color.FromArgb(225, 225, 225);
        DoubleBuffered = true;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

        _topPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 40,
            Padding = new Padding(10, 6, 10, 4),
            BackColor = Color.Black
        };

        _btnSettings = new NonSelectableButton
        {
            Text = "Podešavanja ▾",
            AutoSize = true,
            MinimumSize = new Size(124, 28),
            Padding = new Padding(8, 0, 8, 0),
            Location = new Point(10, 6)
        };

        _settingsMenu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            ShowCheckMargin = true,
            ShowImageMargin = false,
            BackColor = Color.FromArgb(18, 18, 18),
            ForeColor = Color.FromArgb(230, 230, 230)
        };

        // Sekcija 1: Ekran (Zoom)
        var miZoomRoot = new ToolStripMenuItem("Ekran (Zoom)");
        _miZoomFit = new ToolStripMenuItem("Auto (Prilagodi tabu)", null, (_, _) => SetScreenScale(0));
        _miZoom1x = new ToolStripMenuItem("1x (256×256)", null, (_, _) => SetScreenScale(1));
        _miZoom2x = new ToolStripMenuItem("2x (512×512)", null, (_, _) => SetScreenScale(2));
        _miZoom3x = new ToolStripMenuItem("3x (768×768)", null, (_, _) => SetScreenScale(3));
        miZoomRoot.DropDownItems.AddRange([_miZoomFit, _miZoom1x, _miZoom2x, _miZoom3x]);

        // Sekcija 1b: Boja ekrana
        var miColorRoot = new ToolStripMenuItem("Boja ekrana");
        _miColorWhite = new ToolStripMenuItem("Bela (klasična)", null, (_, _) => SetScreenColor(Color.White));
        _miColorGreen = new ToolStripMenuItem("Zelena (fosfor)", null, (_, _) => SetScreenColor(Color.FromArgb(51, 255, 51)));
        _miColorAmber = new ToolStripMenuItem("Ćilibarska (Amber)", null, (_, _) => SetScreenColor(Color.FromArgb(255, 176, 0)));
        _miColorCyan = new ToolStripMenuItem("Svetloplava (Cijan)", null, (_, _) => SetScreenColor(Color.FromArgb(0, 235, 255)));
        _miColorCustom = new ToolStripMenuItem("Izaberi boju...", null, (_, _) => ChooseCustomScreenColor());
        miColorRoot.DropDownItems.AddRange([
            _miColorWhite, _miColorGreen, _miColorAmber, _miColorCyan,
            new ToolStripSeparator(), _miColorCustom
        ]);

        // Sekcija 2: Brzina CPU
        var miSpeedRoot = new ToolStripMenuItem("Brzina CPU");
        _miSpeed100 = new ToolStripMenuItem("100% (1 MHz — normalno)", null, (_, _) => SetCpuSpeed(1.0));
        _miSpeed200 = new ToolStripMenuItem("200% (2 MHz)", null, (_, _) => SetCpuSpeed(2.0));
        _miSpeed500 = new ToolStripMenuItem("500% (5 MHz)", null, (_, _) => SetCpuSpeed(5.0));
        _miSpeed1000 = new ToolStripMenuItem("1000% (10 MHz)", null, (_, _) => SetCpuSpeed(10.0));
        _miSpeedMax = new ToolStripMenuItem("Maksimalno (bez ograničenja)", null, (_, _) => SetCpuSpeed(0.0));
        miSpeedRoot.DropDownItems.AddRange([_miSpeed100, _miSpeed200, _miSpeed500, _miSpeed1000, _miSpeedMax]);

        // Sekcija 3: Vrsta ROM-a
        var miRomRoot = new ToolStripMenuItem("Vrsta ROM-a");
        _miRom13 = new ToolStripMenuItem("ORAO 13 (16 KB — ORAO13.ROM)", null, (_, _) => LoadPresetRom16K("ORAO13.ROM"));
        _miRom103 = new ToolStripMenuItem("ORAO 103 (BAS13 + CRT13)", null, (_, _) => LoadPresetRomPair("BAS13.ROM", "CRT13.ROM"));
        _miRom102 = new ToolStripMenuItem("ORAO 102 (BAS12 + CRT12)", null, (_, _) => LoadPresetRomPair("BAS12.ROM", "CRT12.ROM"));
        var miRomCustom = new ToolStripMenuItem("Učitaj ROM/CRT iz fajla...", null, (_, _) => LoadRomOrCrtDialog());
        miRomRoot.DropDownItems.AddRange([_miRom13, _miRom103, _miRom102, new ToolStripSeparator(), miRomCustom]);

        // Sekcija 4: Programi (TAP) i Kasetofon
        var miLoadTap = new ToolStripMenuItem("Brzo učitaj TAP u RAM...", null, (_, _) => LoadTapDialog());
        var miTapeRoot = new ToolStripMenuItem("Kasetofon (TAP)");
        var miTapeInsert = new ToolStripMenuItem("Ubaci TAP u kasetofon...", null, (_, _) => InsertTapeDialog());
        _miTapePlay = new ToolStripMenuItem("Play (Pokreni kasetu)", null, (_, _) => { _machine.Tape.Play(); UpdateTapeMenuState(); FocusScreen(); });
        _miTapeStop = new ToolStripMenuItem("Stop (Zaustavi kasetu)", null, (_, _) => { _machine.Tape.Stop(); UpdateTapeMenuState(); FocusScreen(); });
        _miTapeRewind = new ToolStripMenuItem("Premotaj na početak (Rewind)", null, (_, _) => { _machine.Tape.Rewind(); UpdateTapeMenuState(); FocusScreen(); });
        _miTapeTurbo = new ToolStripMenuItem("Turbo učitavanje (brzo)", null, (_, _) =>
        {
            _tapeTurbo = !_tapeTurbo;
            _miTapeTurbo.Checked = _tapeTurbo;
            FocusScreen();
        })
        { Checked = true };

        miTapeRoot.DropDownItems.AddRange([
            miTapeInsert, new ToolStripSeparator(),
            _miTapePlay, _miTapeStop, _miTapeRewind,
            new ToolStripSeparator(), _miTapeTurbo
        ]);

        // Sekcija 5: Zvuk
        _miSoundEnabled = new ToolStripMenuItem("Zvuk (Beeper)", null, (_, _) =>
        {
            _machine.Audio.Enabled = !_machine.Audio.Enabled;
            _miSoundEnabled.Checked = _machine.Audio.Enabled;
            FocusScreen();
        })
        { Checked = true };

        // Sekcija 6: Reset
        var miWarmReset = new ToolStripMenuItem("Warm Reset", null, (_, _) => { _machine.WarmReset(); UpdateTapeMenuState(); FocusScreen(); });
        var miColdReset = new ToolStripMenuItem("Cold Reset", null, (_, _) => { _machine.ColdReset(); UpdateTapeMenuState(); FocusScreen(); });

        _settingsMenu.Items.AddRange([
            miZoomRoot, miColorRoot, miSpeedRoot, miRomRoot,
            miLoadTap, miTapeRoot, _miSoundEnabled,
            new ToolStripSeparator(), miWarmReset, miColdReset
        ]);

        _settingsMenu.Closed += (_, _) => FocusScreen();
        _btnSettings.Click += (_, _) => _settingsMenu.Show(_btnSettings, new Point(0, _btnSettings.Height));
        _topPanel.Controls.Add(_btnSettings);

        _tapeProgressBar = new Panel
        {
            Location = new Point(144, 12),
            Size = new Size(160, 16),
            BackColor = Color.FromArgb(28, 28, 28),
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };
        _tapeProgressBar.Paint += (_, e) =>
        {
            int pct = _machine.Tape.ProgressPercent;
            if (pct <= 0)
                return;
            int fillW = (int)Math.Round(_tapeProgressBar.ClientSize.Width * (pct / 100.0));
            using var brush = new SolidBrush(_machine.Tape.IsPlaying ? Color.FromArgb(0, 185, 95) : Color.FromArgb(95, 130, 180));
            e.Graphics.FillRectangle(brush, 0, 0, fillW, _tapeProgressBar.ClientSize.Height);
        };

        _lblTapeStatus = new Label
        {
            Location = new Point(312, 11),
            AutoSize = true,
            ForeColor = Color.FromArgb(200, 200, 200),
            BackColor = Color.Black,
            Text = string.Empty
        };

        _topPanel.Controls.Add(_tapeProgressBar);
        _topPanel.Controls.Add(_lblTapeStatus);

        _screenHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Black
        };
        _screenHost.Resize += (_, _) => LayoutScreen();

        _screenControl = new OraoScreenControl();
        _screenControl.SetFrameBuffer(_screenBitmap);
        _screenControl.MouseDown += (_, _) => FocusScreen();
        _screenControl.KeyDown += OnScreenKeyDown;
        _screenControl.KeyUp += OnScreenKeyUp;
        _screenControl.LostFocus += (_, _) => _pressedKeys.Clear();

        _screenHost.Controls.Add(_screenControl);
        Controls.Add(_screenHost);
        Controls.Add(_topPanel);

        SetScreenScale(0);
        SetScreenColor(Color.White);
        SetCpuSpeed(1.0);
        LoadInitialEpromFiles();
        UpdateTapeMenuState();

        _tickTimer = new System.Windows.Forms.Timer { Interval = 20 };
        _tickTimer.Tick += OnTimerTick;
        _tickTimer.Start();
    }

    public void FocusScreen() => _screenControl.Focus();

    public void ClearPressedKeys() => _pressedKeys.Clear();

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused)
        {
            _tickTimer.Stop();
            _pressedKeys.Clear();
        }
        else
        {
            _frameClock.Restart();
            _tickTimer.Start();
        }
    }

    public void SetScreenScale(int scale)
    {
        _screenScale = Math.Clamp(scale, 0, 3);
        _miZoomFit.Checked = _screenScale == 0;
        _miZoom1x.Checked = _screenScale == 1;
        _miZoom2x.Checked = _screenScale == 2;
        _miZoom3x.Checked = _screenScale == 3;
        LayoutScreen();
        ScaleRequested?.Invoke(_screenScale);
        FocusScreen();
    }

    private void LayoutScreen()
    {
        if (_screenScale == 0)
        {
            _screenControl.Dock = DockStyle.Fill;
        }
        else
        {
            _screenControl.Dock = DockStyle.None;
            int side = OraoVideoRenderer.Width * _screenScale;
            int x = Math.Max(0, (_screenHost.ClientSize.Width - side) / 2);
            int y = Math.Max(0, (_screenHost.ClientSize.Height - side) / 2);
            _screenControl.Location = new Point(x, y);
            _screenControl.Size = new Size(side, side);
        }
        _screenControl.Invalidate();
    }

    public void RunBasicCode(string basicSource, bool coldReset = true, bool autoStart = false)
    {
        if (string.IsNullOrWhiteSpace(basicSource))
            return;

        if (coldReset)
        {
            _machine.ColdReset();
            _machine.StepCycles(500_000, 1.0);
            _machine.EnqueueAutoType("BC\r");
            _machine.StepCycles(500_000, 1.0);
            _machine.EnqueueAutoType("\r");
            _machine.StepCycles(500_000, 1.0);
        }

        string normalized = basicSource
        .Replace("\r\n", "\r")
        .Replace("\n", "\r")
        .TrimEnd('\r');

        _machine.EnqueueAutoType(normalized + "\r");

        if (autoStart)
        {
            _machine.EnqueueAutoType("RUN\r");
        }

        SetPaused(false);
        FocusScreen();
    }

    public void RunMachineCode(
        IEnumerable<(ushort Address, byte[] Bytes)> segments,
        ushort execAddress,
        bool coldReset = true,
        bool autoStart = true,
        bool enterBasic = false)
    {
        if (coldReset)
        {
            _machine.ColdReset();
            _machine.StepCycles(500_000, 1.0); // ulazi u Monitor ('*')

            if (enterBasic)
            {
                _machine.EnqueueAutoType("BC\r");
                _machine.UpdateKeyboardState(_ => false);
                _machine.StepCycles(500_000, 1.0); // 'MEM SIZE ?'

                _machine.EnqueueAutoType("\r");
                _machine.UpdateKeyboardState(_ => false);
                _machine.StepCycles(2_500_000, 1.0); // završi RAM test ($AA) i uđi u READY
            }
        }

        foreach (var (address, bytes) in segments)
        {
            if (bytes.Length > 0)
                _machine.LoadCodeToMemory(address, bytes);
        }

        if (autoStart)
        {
            string cmd = enterBasic
            ? $"LNK {execAddress}\r"
            : $"G{execAddress:X4}\r";

            _machine.EnqueueAutoType(cmd);
            _machine.UpdateKeyboardState(_ => false);
        }

        SetPaused(false);
        FocusScreen();
    }

    private void SetScreenColor(Color color)
    {
        _screenColor = color;
        _miColorWhite.Checked = color.ToArgb() == Color.White.ToArgb();
        _miColorGreen.Checked = color.ToArgb() == Color.FromArgb(51, 255, 51).ToArgb();
        _miColorAmber.Checked = color.ToArgb() == Color.FromArgb(255, 176, 0).ToArgb();
        _miColorCyan.Checked = color.ToArgb() == Color.FromArgb(0, 235, 255).ToArgb();
        _miColorCustom.Checked = !(_miColorWhite.Checked || _miColorGreen.Checked || _miColorAmber.Checked || _miColorCyan.Checked);
        _screenControl.Invalidate();
        FocusScreen();
    }

    private void ChooseCustomScreenColor()
    {
        using var dialog = new ColorDialog { Color = _screenColor, FullOpen = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            SetScreenColor(dialog.Color);
        else
            FocusScreen();
    }

    private void SetCpuSpeed(double factor)
    {
        _cpuSpeedFactor = factor;
        _machine.ThrottleKeyRepeat = factor <= 0.0 || factor > 1.01;
        _miSpeed100.Checked = Math.Abs(factor - 1.0) < 0.01;
        _miSpeed200.Checked = Math.Abs(factor - 2.0) < 0.01;
        _miSpeed500.Checked = Math.Abs(factor - 5.0) < 0.01;
        _miSpeed1000.Checked = Math.Abs(factor - 10.0) < 0.01;
        _miSpeedMax.Checked = factor <= 0.0;
        FocusScreen();
    }

    private void LoadInitialEpromFiles()
    {
        if (TryFindRomFile("ORAO13.ROM", out string orao13))
            _machine.LoadRom(orao13);
        else if (TryFindRomFile("BAS13.ROM", out string bas13) && TryFindRomFile("CRT13.ROM", out string crt13))
        {
            _machine.LoadRom(bas13, OraoMemoryMap.RomC000Start, resetAfterLoad: false);
            _machine.LoadRom(crt13, OraoMemoryMap.RomE000Start, resetAfterLoad: true);
        }
        else if (TryFindRomFile("BAS12.ROM", out string bas12) && TryFindRomFile("CRT12.ROM", out string crt12))
        {
            _machine.LoadRom(bas12, OraoMemoryMap.RomC000Start, resetAfterLoad: false);
            _machine.LoadRom(crt12, OraoMemoryMap.RomE000Start, resetAfterLoad: true);
        }
        UpdateRomMenuChecks();
    }

    private void LoadPresetRom16K(string fileName)
    {
        if (TryFindRomFile(fileName, out string path))
        {
            _machine.LoadRom(path);
            UpdateRomMenuChecks();
            UpdateTapeMenuState();
            FocusScreen();
        }
        else
            LoadRomOrCrtDialog();
    }

    private void LoadPresetRomPair(string basFile, string crtFile)
    {
        if (TryFindRomFile(basFile, out string basPath) && TryFindRomFile(crtFile, out string crtPath))
        {
            _machine.LoadRom(basPath, OraoMemoryMap.RomC000Start, resetAfterLoad: false);
            _machine.LoadRom(crtPath, OraoMemoryMap.RomE000Start, resetAfterLoad: true);
            UpdateRomMenuChecks();
            UpdateTapeMenuState();
            FocusScreen();
        }
        else
            LoadRomOrCrtDialog();
    }

    private static bool TryFindRomFile(string fileName, out string foundPath)
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, fileName),
            Path.Combine(AppContext.BaseDirectory, "EPROM", fileName),
            Path.Combine(AppContext.BaseDirectory, "roms", fileName)
        ];

        foreach (string path in candidates)
        {
            if (File.Exists(path))
            {
                foundPath = path;
                return true;
            }
        }
        foundPath = string.Empty;
        return false;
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
        { FocusScreen(); return; }

        string[] files = dialog.FileNames;
        for (int i = 0; i < files.Length; i++)
            _machine.LoadRom(files[i], loadAddress: null, resetAfterLoad: i == files.Length - 1);

        UpdateRomMenuChecks();
        UpdateTapeMenuState();
        FocusScreen();
    }

    private void LoadTapDialog()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Izaberi ORAO TAP datoteku",
            InitialDirectory = AppContext.BaseDirectory,
            Filter = "ORAO TAP fajlovi (*.tap)|*.tap|Svi fajlovi (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            _pressedKeys.Clear();
            FocusScreen();
            return;
        }

        try
        {
            OraoTapProgram tap = OraoTapLoader.LoadFromFile(dialog.FileName);
            if (tap.Type == OraoTapType.Basic)
            {
                _machine.EnqueueAutoType(tap.BasicText + "\r");
            }
            else
            {
                foreach (OraoTapSegment seg in tap.Segments)
                    _machine.LoadCodeToMemory(seg.StartAddress, seg.Bytes);

                _pressedKeys.Clear();
                _machine.ClearAutoType();

                if (tap.AutoStartAddress.HasValue)
                    _machine.Cpu.Pc = tap.AutoStartAddress.Value;
                else
                {
                    bool touchesInputVector = tap.Segments.Any(s => s.StartAddress <= 0x0215 && s.StartAddress + s.Bytes.Length > 0x0214);
                    bool touchesOutputVector = tap.Segments.Any(s => s.StartAddress <= 0x0217 && s.StartAddress + s.Bytes.Length > 0x0216);
                    ushort inputVec = (ushort)(_machine.Memory[0x0214] | (_machine.Memory[0x0215] << 8));
                    ushort outputVec = (ushort)(_machine.Memory[0x0216] | (_machine.Memory[0x0217] << 8));

                    if (touchesInputVector && inputVec is not (0xE500 or 0xFFFF or 0x0000) && inputVec < 0xC000)
                        _machine.Cpu.Pc = inputVec;
                    else if (touchesOutputVector && outputVec is not (0xE762 or 0xE745 or 0xFFFF or 0x0000) && outputVec < 0xC000)
                        _machine.Cpu.Pc = outputVec;
                    else if (touchesOutputVector)
                        _machine.EnqueueAutoType("\r");
                    else
                    {
                        string summary = string.Join(Environment.NewLine, tap.Segments.Select(s => $"- '{s.Name}' ({s.Bytes.Length} B) -> ${s.StartAddress:X4} ({s.StartAddress})"));
                        MessageBox.Show(this, $"Objektni kod je učitan u RAM:{Environment.NewLine}{summary}", "TAP učitan", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Greška pri učitavanju TAP fajla", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        _pressedKeys.Clear();
        _frameClock.Restart();
        FocusScreen();
    }

    private void InsertTapeDialog()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Izaberi ORAO TAP kasetu",
            InitialDirectory = AppContext.BaseDirectory,
            Filter = "ORAO TAP fajlovi (*.tap)|*.tap|Svi fajlovi (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            _pressedKeys.Clear();
            FocusScreen();
            return;
        }

        try
        { _machine.Tape.LoadTapFile(dialog.FileName); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Greška pri ubacivanju kasete", MessageBoxButtons.OK, MessageBoxIcon.Error); }

        _pressedKeys.Clear();
        _frameClock.Restart();
        UpdateTapeMenuState();
        FocusScreen();
    }

    private void UpdateTapeMenuState()
    {
        bool loaded = _machine.Tape.IsLoaded;
        bool playing = _machine.Tape.IsPlaying;
        int pct = _machine.Tape.ProgressPercent;

        _miTapePlay.Enabled = loaded && !playing;
        _miTapeStop.Enabled = loaded && playing;
        _miTapeRewind.Enabled = loaded;
        _tapeProgressBar.Visible = loaded;

        if (!loaded)
        {
            _lblTapeStatus.Text = string.Empty;
            StatusTitleChanged?.Invoke("ORAO Emulator — C# WinForms (.NET 10)");
        }
        else
        {
            string state = playing ? $"PLAY {pct}%" : (pct >= 100 ? "KRAJ 100%" : $"STOP {pct}%");
            _lblTapeStatus.Text = $"{_machine.Tape.TapeName} — {state}";
            _tapeProgressBar.Invalidate();
            StatusTitleChanged?.Invoke($"ORAO Emulator — Kasetofon: {_machine.Tape.TapeName} [{state}]");
        }
    }

    private void UpdateRomMenuChecks()
    {
        var map = _machine.MemoryMap;
        _miRom13.Checked = map.IsRomC000Loaded && map.RomC000Name.Equals("ORAO13.ROM", StringComparison.OrdinalIgnoreCase);
        _miRom103.Checked = map.RomC000Name.Equals("BAS13.ROM", StringComparison.OrdinalIgnoreCase) && map.RomE000Name.Equals("CRT13.ROM", StringComparison.OrdinalIgnoreCase);
        _miRom102.Checked = map.RomC000Name.Equals("BAS12.ROM", StringComparison.OrdinalIgnoreCase) && map.RomE000Name.Equals("CRT12.ROM", StringComparison.OrdinalIgnoreCase);
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_paused)
            return;

        double elapsedSec = Math.Clamp(_frameClock.Elapsed.TotalSeconds, 0.005, 0.05);
        _frameClock.Restart();

        _machine.UpdateKeyboardState(_pressedKeys.Contains);

        bool turboTape = _tapeTurbo && _machine.Tape.IsActivelyReading(_machine.Cpu.Cycles);
        bool maxSpeed = _cpuSpeedFactor <= 0.0;
        int cycles = (_machine.IsAutoTyping || turboTape || maxSpeed)
            ? 500_000
            : Math.Max(1_000, (int)Math.Round(elapsedSec * 1_000_000.0 * _cpuSpeedFactor));

        double audioScale = maxSpeed
            ? Math.Max(1.0, cycles / (elapsedSec * 1_000_000.0))
            : Math.Max(1.0, _cpuSpeedFactor);

        _machine.StepCycles(cycles, audioScale);

        if (_machine.Tape.IsLoaded)
            UpdateTapeMenuState();

        OraoVideoRenderer.Render(
            _machine.Memory.AsSpan(OraoMachine.VideoRamStart, OraoMachine.VideoRamLength),
            _screenBitmap,
            _screenColor,
            Color.Black);

        _screenControl.Invalidate();
    }

    private void OnScreenKeyDown(object? sender, KeyEventArgs e)
    {
        Keys key = NormalizeKey(e.KeyCode);
        if (_pressedKeys.Add(key))
            _machine.NotifyKeyActivity(resetRepeatCooldown: true);
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void OnScreenKeyUp(object? sender, KeyEventArgs e)
    {
        Keys key = NormalizeKey(e.KeyCode);
        _pressedKeys.Remove(key);
        if (_pressedKeys.All(k => k is Keys.LShiftKey or Keys.LControlKey))
            _machine.NotifyKeyActivity(resetRepeatCooldown: true);
        e.Handled = true;
    }

    private static Keys NormalizeKey(Keys key) => key switch
    {
        Keys.ShiftKey => Keys.LShiftKey,
        Keys.ControlKey => Keys.LControlKey,
        _ => key
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tickTimer.Stop();
            _tickTimer.Dispose();
            _machine.Dispose();
            _screenBitmap.Dispose();
        }
        base.Dispose(disposing);
    }
}