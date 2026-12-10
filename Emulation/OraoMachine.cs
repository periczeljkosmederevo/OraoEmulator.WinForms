using System.Runtime.CompilerServices;
using OraoEmulator.WinForms.IO;

namespace OraoEmulator.WinForms.Emulation;

public sealed class OraoMachine : IDisposable
{
    public const int RamSize = OraoMemoryMap.TotalAddressSpaceSize;
    public const ushort VideoRamStart = OraoMemoryMap.VideoRamStart;
    public const int VideoRamLength = OraoMemoryMap.VideoRamSize; // 8192 bajta = 256x256 bitova

    private const ushort RomGetKeyAddress = 0xE500;

    public OraoMemoryMap MemoryMap { get; } = new();
    public byte[] Memory => MemoryMap.RawArray;
    public Cpu6502 Cpu { get; }
    public OraoAudio Audio { get; } = new();
    public OraoTapeDeck Tape { get; } = new();

    private readonly Queue<byte> _autoTypeBytes = new();
    private bool _autoTypeKickPending;

    private Func<Keys, bool> _isKeyDown = _ => false;
    private bool _inGetKey;
    private byte _getKeyEntrySp;
    private bool _suppressKeysUntilReleaseOrRepeat;
    private long _nextKeyRepeatAllowedMs;

    public bool IsAutoTyping => _autoTypeBytes.Count > 0 || _autoTypeKickPending;
    public bool ThrottleKeyRepeat { get; set; }

    // Matrica tastature iz Python verzije: adresa -> niz tastera (bitovi 16, 32, 64, 128)
    private static readonly Dictionary<ushort, Keys[]> KeyboardMatrix = new()
    {
        [0x83FE] = [Keys.P, Keys.OemCloseBrackets, Keys.OemOpenBrackets, Keys.OemMinus],
        [0x83FF] = [Keys.Oem2, Keys.D0],
        [0x85FE] = [Keys.OemSemicolon, Keys.OemQuotes, Keys.Oem5, Keys.Oemplus],
        [0x85FF] = [Keys.Back, Keys.Oemtilde],
        [0x86FE] = [Keys.F, Keys.H, Keys.G, Keys.N],
        [0x86FF] = [Keys.B, Keys.V],
        [0x877E] = [Keys.D, Keys.A, Keys.S, Keys.Y],
        [0x877F] = [Keys.X, Keys.C],
        [0x87BE] = [Keys.L, Keys.J, Keys.K, Keys.M],
        [0x87BF] = [Keys.Oemcomma, Keys.OemPeriod],
        [0x87DE] = [Keys.E, Keys.Q, Keys.W, Keys.D1],
        [0x87DF] = [Keys.D2, Keys.D3],
        [0x87EE] = [Keys.O, Keys.I, Keys.U, Keys.D7],
        [0x87EF] = [Keys.D8, Keys.D9],
        [0x87F6] = [Keys.R, Keys.Z, Keys.T, Keys.D6],
        [0x87F7] = [Keys.D5, Keys.D4],
        [0x87FA] = [Keys.F1, Keys.F2, Keys.F3, Keys.F4],
        [0x87FD] = [Keys.Return, Keys.LControlKey],
        [0x87FC] = [Keys.Left, Keys.Up, Keys.Down, Keys.Right],
        [0x87FB] = [Keys.Space, Keys.LShiftKey]
    };

    public OraoMachine()
    {
        Cpu = new Cpu6502(this);
        ColdReset();
    }

    public void LoadRom(string filePath, ushort? loadAddress = null, bool resetAfterLoad = true)
    {
        byte[] data = File.ReadAllBytes(filePath);
        string fileName = Path.GetFileName(filePath);

        if (data.Length == OraoMemoryMap.Rom16KSize)
        {
            MemoryMap.LoadRom16K(data, fileName);
        }
        else if (data.Length == OraoMemoryMap.RomBlockSize)
        {
            ushort target = loadAddress ?? Detect8KRomAddress(fileName, data);
            MemoryMap.LoadRom8K(data, target, fileName);
        }
        else
        {
            ushort target = loadAddress ?? OraoMemoryMap.RomC000Start;
            int maxLen = Math.Min(data.Length, RamSize - target);
            Buffer.BlockCopy(data, 0, MemoryMap.RawArray, target, maxLen);
        }

        if (resetAfterLoad)
        {
            ColdReset();
        }
    }

    private static ushort Detect8KRomAddress(string fileName, byte[] data)
    {
        if (fileName.StartsWith("CRT", StringComparison.OrdinalIgnoreCase))
            return OraoMemoryMap.RomE000Start;

        if (fileName.StartsWith("BAS", StringComparison.OrdinalIgnoreCase))
            return OraoMemoryMap.RomC000Start;

        ushort resetVec = (ushort)(data[0x1FFC] | (data[0x1FFD] << 8));
        if (resetVec >= OraoMemoryMap.RomE000Start && resetVec != 0xFFFF)
            return OraoMemoryMap.RomE000Start;

        return OraoMemoryMap.RomC000Start;
    }

    public void ColdReset()
    {
        MemoryMap.ClearRam();
        WarmReset();
    }

    public void WarmReset()
    {
        ushort resetVec = ReadWord(0xFFFC);
        ushort startPc = resetVec != 0xFFFF ? resetVec : (ushort)0xFF89;
        Cpu.ResetRegisters(startPc);
        Audio.Reset();
        ClearAutoType();
        _inGetKey = false;
        _suppressKeysUntilReleaseOrRepeat = false;
        Tape.Stop();
    }

    /// <summary>
    /// Kasnije iz ORAO BASKET-a: ubacuje kod iz Assemblera ili BASIC-a direktno u RAM.
    /// </summary>
    public void LoadCodeToMemory(ushort address, ReadOnlySpan<byte> bytes, ushort? jumpToPc = null)
    {
        if (address + bytes.Length > RamSize)
            throw new ArgumentOutOfRangeException(nameof(address), "Podaci prelaze 64KB adresni prostor.");

        bytes.CopyTo(MemoryMap.RawArray.AsSpan(address));
        if (jumpToPc.HasValue)
        {
            Cpu.Pc = jumpToPc.Value;
        }
    }

    public void EnqueueAutoType(string text)
    {
        foreach (char ch in text)
        {
            if (ch == '\n')
                continue;

            byte b = (byte)(ch & 0x7F);
            _autoTypeBytes.Enqueue(b);
        }

        // Ako je CPU već unutar GETKEY petlje ($E500+), pritisni jedan Return da izađe i pozove $E500
        if (_autoTypeBytes.Count > 0 && Cpu.Pc != RomGetKeyAddress)
        {
            _autoTypeKickPending = true;
        }
    }

    public void ClearAutoType()
    {
        _autoTypeBytes.Clear();
        _autoTypeKickPending = false;
    }

    public void NotifyKeyActivity(bool resetRepeatCooldown)
    {
        if (resetRepeatCooldown)
        {
            _suppressKeysUntilReleaseOrRepeat = false;
            _nextKeyRepeatAllowedMs = 0;
        }
    }

    public void UpdateKeyboardState(Func<Keys, bool> isKeyDown)
    {
        _isKeyDown = isKeyDown;
        ApplyKeyboardMatrix();
    }

    private void ApplyKeyboardMatrix()
    {
        if (_suppressKeysUntilReleaseOrRepeat && Environment.TickCount64 >= _nextKeyRepeatAllowedMs)
        {
            _suppressKeysUntilReleaseOrRepeat = false;
            _nextKeyRepeatAllowedMs = Environment.TickCount64 + 50;
        }

        byte[] bitWeights = [16, 32, 64, 128];

        foreach (var (address, keys) in KeyboardMatrix)
        {
            int mask = 0;
            for (int i = 0; i < keys.Length && i < bitWeights.Length; i++)
            {
                Keys k = keys[i];
                bool kickReturn = _autoTypeKickPending && k == Keys.Return;
                bool isModifier = k is Keys.LShiftKey or Keys.LControlKey;
                bool pressed = kickReturn || (_isKeyDown(k) && (isModifier || !_suppressKeysUntilReleaseOrRepeat));

                if (pressed)
                    mask += bitWeights[i];
            }

            MemoryMap.RawArray[address] = (byte)(~mask & 0xFF);
        }
    }

    public void StepCycles(int targetCycles, double audioSpeedScale = 1.0)
    {
        long startCycles = Cpu.Cycles;
        long endCycles = startCycles + targetCycles;
        while (Cpu.Cycles < endCycles)
        {
            // Direktno ubacivanje karaktera kada CRT ROM čeka taster na $E500 (GETKEY)
            if (_autoTypeBytes.Count > 0 && Cpu.Pc == RomGetKeyAddress)
            {
                if (_autoTypeKickPending)
                {
                    _autoTypeKickPending = false;
                    UpdateKeyboardState(_ => false);
                }

                byte ch = _autoTypeBytes.Dequeue();
                Cpu.A = ch;
                MemoryMap.WriteDebug(0x00FC, ch);
                Cpu.Flags = (byte)((Cpu.Flags & ~(Cpu6502.ZeroFlag | Cpu6502.NegativeFlag))
                    | (ch == 0 ? Cpu6502.ZeroFlag : 0)
                    | ((ch & 0x80) != 0 ? Cpu6502.NegativeFlag : 0));
                Cpu.ReturnFromSubroutine();
                Cpu.Cycles += 6;
                continue;
            }

            if (ThrottleKeyRepeat && _autoTypeBytes.Count == 0)
            {
                if (!_inGetKey && Cpu.Pc == RomGetKeyAddress)
                {
                    _inGetKey = true;
                    _getKeyEntrySp = Cpu.Sp;
                }
            }

            Cpu.Step();

            if (_inGetKey && Cpu.Sp == (byte)((_getKeyEntrySp + 2) & 0xFF))
            {
                _inGetKey = false;
                if (ThrottleKeyRepeat)
                {
                    bool wasRepeating = _nextKeyRepeatAllowedMs > Environment.TickCount64 - 120;
                    _suppressKeysUntilReleaseOrRepeat = true;
                    _nextKeyRepeatAllowedMs = Environment.TickCount64 + (wasRepeating ? 50 : 400);
                    ApplyKeyboardMatrix();
                }
            }
        }

        Tape.CheckAutoStop(Cpu.Cycles);

        if (!IsAutoTyping && !Tape.IsActivelyReading(Cpu.Cycles))
        {
            Audio.RenderFrame(startCycles, Cpu.Cycles, audioSpeedScale);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte ReadByte(ushort addr)
    {
        if (addr == 0x87FF)
        {
            return Tape.ReadPort(Cpu.Cycles);
        }

        if (addr >= 0x8800 && addr <= 0x8FFF)
        {
            Audio.ToggleSpeaker(Cpu.Cycles);
        }

        return MemoryMap.Read(addr);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteByte(ushort addr, byte value)
    {
        if (addr >= 0x8800 && addr <= 0x8FFF)
        {
            Audio.ToggleSpeaker(Cpu.Cycles);
        }

        MemoryMap.Write(addr, value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort ReadWord(ushort addr)
    {
        byte lo = ReadByte(addr);
        byte hi = ReadByte((ushort)((addr + 1) & 0xFFFF));
        return (ushort)((hi << 8) | lo);
    }

    public byte[] CrtData => MemoryMap.AsSpan(OraoMemoryMap.RomE000Start, OraoMemoryMap.RomBlockSize).ToArray();

    public void LoadCrt(string filePath, bool resetAfterLoad = true)
    {
        LoadRom(filePath, OraoMemoryMap.RomE000Start, resetAfterLoad);
    }

    public void Dispose()
    {
        Audio.Dispose();
    }
}