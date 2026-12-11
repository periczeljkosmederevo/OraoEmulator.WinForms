namespace OraoEmulator.WinForms;

public partial class MainForm : Form
{
    private readonly OraoEmulatorControl _emulatorControl;

    public MainForm()
    {
        Text = "ORAO Emulator — C# WinForms (.NET 10)";
        BackColor = Color.Black;
        ForeColor = Color.FromArgb(225, 225, 225);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        KeyPreview = true;

        _emulatorControl = new OraoEmulatorControl { Dock = DockStyle.Fill };
        _emulatorControl.StatusTitleChanged += title => Text = title;
        _emulatorControl.ScaleRequested += scale =>
        {
            if (scale <= 0)
                return;
            int side = 256 * scale;
            ClientSize = new Size(Math.Max(side + 32, 480), side + 58);
        };

        Controls.Add(_emulatorControl);
        _emulatorControl.SetScreenScale(3);

        Load += (_, _) => _emulatorControl.FocusScreen();
        Deactivate += (_, _) => _emulatorControl.ClearPressedKeys();
    }
}