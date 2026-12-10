namespace OraoEmulator.WinForms.Emulation;

public sealed class OraoMemoryMap
{
    public const int TotalAddressSpaceSize = 0x10000; // 64 KB
    public const ushort RamStart = 0x0000;
    public const int RamSize = 0x6000; // 24 KB
    public const ushort VideoRamStart = 0x6000;
    public const int VideoRamSize = 0x2000; // 8 KB
    public const ushort IoStart = 0x8000;
    public const int IoSize = 0x4000; // 16 KB ($8000-$BFFF)
    public const ushort RomC000Start = 0xC000;
    public const int RomBlockSize = 0x2000; // 8 KB
    public const int Rom16KSize = 0x4000;   // 16 KB
    public const ushort RomE000Start = 0xE000;

    private readonly byte[] _memory = new byte[TotalAddressSpaceSize];
    private bool _romC000Loaded;
    private bool _romE000Loaded;

    public string RomC000Name { get; private set; } = string.Empty;
    public string RomE000Name { get; private set; } = string.Empty;
    public bool IsRomC000Loaded => _romC000Loaded;
    public bool IsRomE000Loaded => _romE000Loaded;

    public OraoMemoryMap()
    {
        ClearAll(0xFF);
    }

    public ReadOnlySpan<byte> AsSpan(int start, int length) => _memory.AsSpan(start, length);

    public byte[] RawArray => _memory;

    public void ClearAll(byte fillValue = 0xFF)
    {
        Array.Fill(_memory, fillValue);
        _romC000Loaded = false;
        _romE000Loaded = false;
        RomC000Name = string.Empty;
        RomE000Name = string.Empty;
    }

    public void ClearRam()
    {
        Array.Fill(_memory, (byte)0x00, RamStart, RamSize);
        Array.Fill(_memory, (byte)0x00, VideoRamStart, VideoRamSize);
        Array.Fill(_memory, (byte)0xFF, IoStart, IoSize);
    }

    public void LoadRom8K(string filePath, ushort targetStartAddress)
    {
        byte[] data = File.ReadAllBytes(filePath);
        LoadRom8K(data, targetStartAddress, Path.GetFileName(filePath));
    }

    public void LoadRom8K(ReadOnlySpan<byte> data, ushort targetStartAddress, string sourceName = "ROM")
    {
        if (targetStartAddress != RomC000Start && targetStartAddress != RomE000Start)
        {
            throw new ArgumentException(
                "8 KB ROM blokovi se učitavaju na $C000 ili $E000.",
                nameof(targetStartAddress));
        }

        if (data.Length != RomBlockSize)
        {
            throw new ArgumentException(
                $"Očekivan je ROM od tačno {RomBlockSize} bajtova (8 KB), a dobijeno je {data.Length} bajtova.",
                nameof(data));
        }

        data.CopyTo(_memory.AsSpan(targetStartAddress, RomBlockSize));

        if (targetStartAddress == RomC000Start)
        {
            _romC000Loaded = true;
            RomC000Name = sourceName;
        }
        else
        {
            _romE000Loaded = true;
            RomE000Name = sourceName;
        }
    }

    public void LoadRom16K(string filePath)
    {
        byte[] data = File.ReadAllBytes(filePath);
        LoadRom16K(data, Path.GetFileName(filePath));
    }

    public void LoadRom16K(ReadOnlySpan<byte> data, string sourceName = "ROM16K")
    {
        if (data.Length != Rom16KSize)
        {
            throw new ArgumentException(
                $"Očekivan je ROM od tačno {Rom16KSize} bajtova (16 KB), a dobijeno je {data.Length} bajtova.",
                nameof(data));
        }

        LoadRom8K(data[..RomBlockSize], RomC000Start, sourceName);
        LoadRom8K(data.Slice(RomBlockSize, RomBlockSize), RomE000Start, sourceName);
    }

    public byte Read(ushort address) => _memory[address];

    public void Write(ushort address, byte value)
    {
        if (_romC000Loaded && address >= RomC000Start && address < RomC000Start + RomBlockSize)
        {
            return;
        }

        if (_romE000Loaded && address >= RomE000Start && address < RomE000Start + RomBlockSize)
        {
            return;
        }

        _memory[address] = value;
    }

    public byte ReadDebug(ushort address) => _memory[address];

    public void WriteDebug(ushort address, byte value) => _memory[address] = value;
}