using System.Runtime.CompilerServices;

namespace OraoEmulator.WinForms.Emulation;

public sealed class Cpu6502
{
    public const byte CarryFlag = 1 << 0;
    public const byte ZeroFlag = 1 << 1;
    public const byte InterruptFlag = 1 << 2;
    public const byte DecimalFlag = 1 << 3;
    public const byte BreakFlag = 1 << 4;
    public const byte UnusedFlag = 1 << 5;
    public const byte OverflowFlag = 1 << 6;
    public const byte NegativeFlag = 1 << 7;

    private readonly OraoMachine _bus;
    private readonly OpcodeEntry[] _opcodes;

    public byte A { get; set; }
    public byte X { get; set; }
    public byte Y { get; set; }
    public byte Sp { get; set; } = 0xFF;
    public ushort Pc { get; set; } = 0xFF89;
    public byte Flags { get; set; } = BreakFlag | UnusedFlag;
    public long Cycles { get; set; }

    private enum AddrMode
    {
        Implied,
        Immediate,
        ZeroPage,
        ZeroPageX,
        ZeroPageY,
        Absolute,
        AbsoluteX,
        AbsoluteY,
        IndirectX,
        IndirectY,
        Indirect,
        Jump,
        Relative
    }

    private readonly record struct OpcodeEntry(Action<ushort?> Instruction, AddrMode Mode, int Cycles);

    public Cpu6502(OraoMachine bus)
    {
        _bus = bus;
        _opcodes = BuildOpcodeTable();
    }

    public void ResetRegisters(ushort startPc)
    {
        A = 0;
        X = 0;
        Y = 0;
        Sp = 0xFF;
        Flags = BreakFlag | UnusedFlag;
        Pc = startPc;
        Cycles = 0;
    }

    public void ReturnFromSubroutine()
    {
        Pc = (ushort)((PopWord() + 1) & 0xFFFF);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool GetFlag(byte flag) => (Flags & flag) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetFlag(byte flag, bool value)
    {
        if (value)
            Flags = (byte)(Flags | flag);
        else
            Flags = (byte)(Flags & ~flag);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte SetNz(int value)
    {
        byte b = (byte)(value & 0xFF);
        SetFlag(ZeroFlag, b == 0);
        SetFlag(NegativeFlag, (b & 0x80) != 0);
        return b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte ReadOperand(ushort? addr) => addr.HasValue ? _bus.ReadByte(addr.Value) : A;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteOperand(ushort? addr, byte value)
    {
        if (addr.HasValue)
            _bus.WriteByte(addr.Value, value);
        else
            A = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadZeroPageWord(byte zpAddr)
    {
        byte lo = _bus.ReadByte(zpAddr);
        byte hi = _bus.ReadByte((byte)((zpAddr + 1) & 0xFF));
        return (ushort)((hi << 8) | lo);
    }

    private void PushByte(byte value)
    {
        _bus.WriteByte((ushort)(0x0100 + Sp), value);
        Sp = (byte)((Sp - 1) & 0xFF);
    }

    private byte PopByte()
    {
        Sp = (byte)((Sp + 1) & 0xFF);
        return _bus.ReadByte((ushort)(0x0100 + Sp));
    }

    private void PushWord(ushort value)
    {
        PushByte((byte)((value >> 8) & 0xFF));
        PushByte((byte)(value & 0xFF));
    }

    private ushort PopWord()
    {
        byte lo = PopByte();
        byte hi = PopByte();
        return (ushort)((hi << 8) | lo);
    }

    private ushort? ResolveAddress(AddrMode mode)
    {
        switch (mode)
        {
            case AddrMode.Implied:
                return null;

            case AddrMode.Immediate:
                return Pc;

            case AddrMode.ZeroPage:
                return _bus.ReadByte(Pc);

            case AddrMode.ZeroPageX:
                return (ushort)((_bus.ReadByte(Pc) + X) & 0xFF);

            case AddrMode.ZeroPageY:
                return (ushort)((_bus.ReadByte(Pc) + Y) & 0xFF);

            case AddrMode.Absolute:
            case AddrMode.Jump:
                return _bus.ReadWord(Pc);

            case AddrMode.AbsoluteX:
                return (ushort)((_bus.ReadWord(Pc) + X) & 0xFFFF);

            case AddrMode.AbsoluteY:
                return (ushort)((_bus.ReadWord(Pc) + Y) & 0xFFFF);

            case AddrMode.IndirectX:
            {
                byte zpAddr = (byte)((_bus.ReadByte(Pc) + X) & 0xFF);
                return ReadZeroPageWord(zpAddr);
            }

            case AddrMode.IndirectY:
            {
                byte zpAddr = _bus.ReadByte(Pc);
                return (ushort)((ReadZeroPageWord(zpAddr) + Y) & 0xFFFF);
            }

            case AddrMode.Indirect:
            {
                ushort ptr = _bus.ReadWord(Pc);
                byte lo = _bus.ReadByte(ptr);
                ushort hiAddr = (ushort)((ptr & 0xFF00) | ((ptr + 1) & 0x00FF));
                byte hi = _bus.ReadByte(hiAddr);
                return (ushort)((hi << 8) | lo);
            }

            case AddrMode.Relative:
            {
                sbyte offset = (sbyte)_bus.ReadByte(Pc);
                return (ushort)((Pc + offset) & 0xFFFF);
            }

            default:
                return null;
        }
    }

    private static int GetExtraPcAdvance(AddrMode mode) => mode switch
    {
        AddrMode.Implied => 0,
        AddrMode.Immediate or AddrMode.ZeroPage or AddrMode.ZeroPageX or AddrMode.ZeroPageY
            or AddrMode.IndirectX or AddrMode.IndirectY or AddrMode.Relative => 1,
        AddrMode.Absolute or AddrMode.AbsoluteX or AddrMode.AbsoluteY
            or AddrMode.Indirect or AddrMode.Jump => 2,
        _ => 0
    };

    public void Step()
    {
        byte opcode = _bus.ReadByte(Pc);
        Pc = (ushort)((Pc + 1) & 0xFFFF);

        OpcodeEntry entry = _opcodes[opcode];
        ushort? addr = ResolveAddress(entry.Mode);
        entry.Instruction(addr);

        Pc = (ushort)((Pc + GetExtraPcAdvance(entry.Mode)) & 0xFFFF);
        Cycles += entry.Cycles;
    }

    private void Branch(ushort? addr, byte flag, bool expected)
    {
        if (addr.HasValue && GetFlag(flag) == expected)
        {
            ushort nextPc = (ushort)((Pc + 1) & 0xFFFF);
            ushort targetPc = (ushort)((addr.Value + 1) & 0xFFFF);
            Cycles += (nextPc & 0xFF00) != (targetPc & 0xFF00) ? 2 : 1;
            Pc = addr.Value;
        }
    }

    private void Adc(byte arg)
    {
        int carryIn = GetFlag(CarryFlag) ? 1 : 0;

        if (!GetFlag(DecimalFlag))
        {
            int sum = arg + A + carryIn;
            bool overflow = ((~(arg ^ A)) & (A ^ sum) & 0x80) != 0;
            SetFlag(OverflowFlag, overflow);
            SetFlag(CarryFlag, sum > 255);
            A = SetNz(sum);
            return;
        }

        int lo = (A & 0x0F) + (arg & 0x0F) + carryIn;
        if (lo > 9)
            lo += 6;

        int hi = (A >> 4) + (arg >> 4) + (lo > 0x0F ? 1 : 0);
        int binSum = A + arg + carryIn;
        SetFlag(ZeroFlag, (binSum & 0xFF) == 0);
        SetFlag(NegativeFlag, (hi & 0x08) != 0);
        SetFlag(OverflowFlag, ((~(A ^ arg)) & (A ^ (hi << 4)) & 0x80) != 0);

        if (hi > 9)
            hi += 6;

        SetFlag(CarryFlag, hi > 0x0F);
        A = (byte)(((hi & 0x0F) << 4) | (lo & 0x0F));
    }

    private void Sbc(byte arg)
    {
        if (!GetFlag(DecimalFlag))
        {
            Adc((byte)~arg);
            return;
        }

        int borrow = GetFlag(CarryFlag) ? 0 : 1;
        int lo = (A & 0x0F) - (arg & 0x0F) - borrow;
        int hi = (A >> 4) - (arg >> 4);

        if (lo < 0)
        {
            lo -= 6;
            hi -= 1;
        }

        if (hi < 0)
            hi -= 6;

        int binDiff = A - arg - borrow;
        SetFlag(CarryFlag, binDiff >= 0);
        SetFlag(ZeroFlag, (binDiff & 0xFF) == 0);
        SetFlag(NegativeFlag, (binDiff & 0x80) != 0);
        SetFlag(OverflowFlag, (((A ^ arg) & (A ^ binDiff)) & 0x80) != 0);
        A = (byte)(((hi & 0x0F) << 4) | (lo & 0x0F));
    }

    private void Compare(byte registerValue, ushort? addr)
    {
        byte op = ReadOperand(addr);
        int diff = registerValue - op;
        SetFlag(CarryFlag, diff >= 0);
        SetNz(diff);
    }

    private OpcodeEntry[] BuildOpcodeTable()
    {
        var table = new OpcodeEntry[256];
        var nop = new OpcodeEntry(_ => { }, AddrMode.Implied, 2);
        Array.Fill(table, nop);

        // Transferi i stek
        table[0xAA] = new(_ => X = SetNz(A), AddrMode.Implied, 2); // TAX
        table[0x8A] = new(_ => A = SetNz(X), AddrMode.Implied, 2); // TXA
        table[0xA8] = new(_ => Y = SetNz(A), AddrMode.Implied, 2); // TAY
        table[0x98] = new(_ => A = SetNz(Y), AddrMode.Implied, 2); // TYA
        table[0xBA] = new(_ => X = SetNz(Sp), AddrMode.Implied, 2); // TSX
        table[0x9A] = new(_ => Sp = X, AddrMode.Implied, 2);        // TXS

        table[0x08] = new(_ => PushByte((byte)(Flags | BreakFlag | UnusedFlag)), AddrMode.Implied, 3);      // PHP
        table[0x48] = new(_ => PushByte(A), AddrMode.Implied, 3);                                          // PHA
        table[0x28] = new(_ => Flags = (byte)((PopByte() & ~BreakFlag) | UnusedFlag), AddrMode.Implied, 4); // PLP
        table[0x68] = new(_ => A = SetNz(PopByte()), AddrMode.Implied, 4);                                 // PLA
        table[0xEA] = nop;                                                                                 // NOP

        // Load / Store
        table[0xA9] = new(a => A = SetNz(ReadOperand(a)), AddrMode.Immediate, 2);
        table[0xA5] = new(a => A = SetNz(ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0xB5] = new(a => A = SetNz(ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0xAD] = new(a => A = SetNz(ReadOperand(a)), AddrMode.Absolute, 4);
        table[0xBD] = new(a => A = SetNz(ReadOperand(a)), AddrMode.AbsoluteX, 5);
        table[0xB9] = new(a => A = SetNz(ReadOperand(a)), AddrMode.AbsoluteY, 5);
        table[0xA1] = new(a => A = SetNz(ReadOperand(a)), AddrMode.IndirectX, 6);
        table[0xB1] = new(a => A = SetNz(ReadOperand(a)), AddrMode.IndirectY, 6);

        table[0xA2] = new(a => X = SetNz(ReadOperand(a)), AddrMode.Immediate, 2);
        table[0xA6] = new(a => X = SetNz(ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0xB6] = new(a => X = SetNz(ReadOperand(a)), AddrMode.ZeroPageY, 4);
        table[0xAE] = new(a => X = SetNz(ReadOperand(a)), AddrMode.Absolute, 4);
        table[0xBE] = new(a => X = SetNz(ReadOperand(a)), AddrMode.AbsoluteY, 5);

        table[0xA0] = new(a => Y = SetNz(ReadOperand(a)), AddrMode.Immediate, 2);
        table[0xA4] = new(a => Y = SetNz(ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0xB4] = new(a => Y = SetNz(ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0xAC] = new(a => Y = SetNz(ReadOperand(a)), AddrMode.Absolute, 4);
        table[0xBC] = new(a => Y = SetNz(ReadOperand(a)), AddrMode.AbsoluteX, 5);

        table[0x85] = new(a => WriteOperand(a, A), AddrMode.ZeroPage, 3);
        table[0x95] = new(a => WriteOperand(a, A), AddrMode.ZeroPageX, 4);
        table[0x8D] = new(a => WriteOperand(a, A), AddrMode.Absolute, 4);
        table[0x9D] = new(a => WriteOperand(a, A), AddrMode.AbsoluteX, 5);
        table[0x99] = new(a => WriteOperand(a, A), AddrMode.AbsoluteY, 5);
        table[0x81] = new(a => WriteOperand(a, A), AddrMode.IndirectX, 6);
        table[0x91] = new(a => WriteOperand(a, A), AddrMode.IndirectY, 6);

        table[0x86] = new(a => WriteOperand(a, X), AddrMode.ZeroPage, 3);
        table[0x96] = new(a => WriteOperand(a, X), AddrMode.ZeroPageY, 4);
        table[0x8E] = new(a => WriteOperand(a, X), AddrMode.Absolute, 4);

        table[0x84] = new(a => WriteOperand(a, Y), AddrMode.ZeroPage, 3);
        table[0x94] = new(a => WriteOperand(a, Y), AddrMode.ZeroPageX, 4);
        table[0x8C] = new(a => WriteOperand(a, Y), AddrMode.Absolute, 4);

        // Logičke instrukcije AND / ORA / EOR / BIT
        table[0x29] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.Immediate, 2);
        table[0x25] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0x35] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0x2D] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.Absolute, 4);
        table[0x3D] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.AbsoluteX, 5);
        table[0x39] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.AbsoluteY, 5);
        table[0x21] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.IndirectX, 6);
        table[0x31] = new(a => A = SetNz(A & ReadOperand(a)), AddrMode.IndirectY, 6);

        table[0x09] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.Immediate, 2);
        table[0x05] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0x15] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0x0D] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.Absolute, 4);
        table[0x1D] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.AbsoluteX, 5);
        table[0x19] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.AbsoluteY, 5);
        table[0x01] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.IndirectX, 6);
        table[0x11] = new(a => A = SetNz(A | ReadOperand(a)), AddrMode.IndirectY, 6);

        table[0x49] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.Immediate, 2);
        table[0x45] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0x55] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0x4D] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.Absolute, 4);
        table[0x5D] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.AbsoluteX, 5);
        table[0x59] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.AbsoluteY, 5);
        table[0x41] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.IndirectX, 6);
        table[0x51] = new(a => A = SetNz(A ^ ReadOperand(a)), AddrMode.IndirectY, 6);

        table[0x24] = new(a =>
        {
            byte op = ReadOperand(a);
            SetFlag(ZeroFlag, (op & A) == 0);
            SetFlag(NegativeFlag, (op & NegativeFlag) != 0);
            SetFlag(OverflowFlag, (op & OverflowFlag) != 0);
        }, AddrMode.ZeroPage, 3);
        table[0x2C] = new(a =>
        {
            byte op = ReadOperand(a);
            SetFlag(ZeroFlag, (op & A) == 0);
            SetFlag(NegativeFlag, (op & NegativeFlag) != 0);
            SetFlag(OverflowFlag, (op & OverflowFlag) != 0);
        }, AddrMode.Absolute, 4);

        // Flegovi
        table[0x18] = new(_ => SetFlag(CarryFlag, false), AddrMode.Implied, 2);     // CLC
        table[0x38] = new(_ => SetFlag(CarryFlag, true), AddrMode.Implied, 2);      // SEC
        table[0xD8] = new(_ => SetFlag(DecimalFlag, false), AddrMode.Implied, 2);   // CLD
        table[0xF8] = new(_ => SetFlag(DecimalFlag, true), AddrMode.Implied, 2);    // SED
        table[0x58] = new(_ => SetFlag(InterruptFlag, false), AddrMode.Implied, 2); // CLI
        table[0x78] = new(_ => SetFlag(InterruptFlag, true), AddrMode.Implied, 2);  // SEI
        table[0xB8] = new(_ => SetFlag(OverflowFlag, false), AddrMode.Implied, 2);  // CLV

        // INC / DEC / INX / INY / DEX / DEY
        table[0xE8] = new(_ => X = SetNz(X + 1), AddrMode.Implied, 2);
        table[0xC8] = new(_ => Y = SetNz(Y + 1), AddrMode.Implied, 2);
        table[0xCA] = new(_ => X = SetNz(X - 1), AddrMode.Implied, 2);
        table[0x88] = new(_ => Y = SetNz(Y - 1), AddrMode.Implied, 2);

        table[0xE6] = new(a => WriteOperand(a, SetNz(ReadOperand(a) + 1)), AddrMode.ZeroPage, 5);
        table[0xF6] = new(a => WriteOperand(a, SetNz(ReadOperand(a) + 1)), AddrMode.ZeroPageX, 6);
        table[0xEE] = new(a => WriteOperand(a, SetNz(ReadOperand(a) + 1)), AddrMode.Absolute, 6);
        table[0xFE] = new(a => WriteOperand(a, SetNz(ReadOperand(a) + 1)), AddrMode.AbsoluteX, 7);

        table[0xC6] = new(a => WriteOperand(a, SetNz(ReadOperand(a) - 1)), AddrMode.ZeroPage, 5);
        table[0xD6] = new(a => WriteOperand(a, SetNz(ReadOperand(a) - 1)), AddrMode.ZeroPageX, 6);
        table[0xCE] = new(a => WriteOperand(a, SetNz(ReadOperand(a) - 1)), AddrMode.Absolute, 6);
        table[0xDE] = new(a => WriteOperand(a, SetNz(ReadOperand(a) - 1)), AddrMode.AbsoluteX, 7);

        // Shift i Rotate (ASL, LSR, ROL, ROR)
        Action<ushort?> asl = a =>
        {
            byte op = ReadOperand(a);
            SetFlag(CarryFlag, (op & 0x80) != 0);
            WriteOperand(a, SetNz((op << 1) & 0xFE));
        };
        table[0x0A] = new(asl, AddrMode.Implied, 2);
        table[0x06] = new(asl, AddrMode.ZeroPage, 5);
        table[0x16] = new(asl, AddrMode.ZeroPageX, 6);
        table[0x0E] = new(asl, AddrMode.Absolute, 6);
        table[0x1E] = new(asl, AddrMode.AbsoluteX, 7);

        Action<ushort?> lsr = a =>
        {
            byte op = ReadOperand(a);
            SetFlag(NegativeFlag, false);
            SetFlag(CarryFlag, (op & 1) != 0);
            byte shifted = (byte)((op >> 1) & 0x7F);
            WriteOperand(a, shifted);
            SetFlag(ZeroFlag, shifted == 0);
        };
        table[0x4A] = new(lsr, AddrMode.Implied, 2);
        table[0x46] = new(lsr, AddrMode.ZeroPage, 5);
        table[0x56] = new(lsr, AddrMode.ZeroPageX, 6);
        table[0x4E] = new(lsr, AddrMode.Absolute, 6);
        table[0x5E] = new(lsr, AddrMode.AbsoluteX, 7);

        Action<ushort?> rol = a =>
        {
            byte op = ReadOperand(a);
            int val = (op << 1) + (GetFlag(CarryFlag) ? 1 : 0);
            SetFlag(CarryFlag, val > 255);
            WriteOperand(a, SetNz(val & 0xFF));
        };
        table[0x2A] = new(rol, AddrMode.Implied, 2);
        table[0x26] = new(rol, AddrMode.ZeroPage, 5);
        table[0x36] = new(rol, AddrMode.ZeroPageX, 6);
        table[0x2E] = new(rol, AddrMode.Absolute, 6);
        table[0x3E] = new(rol, AddrMode.AbsoluteX, 7);

        Action<ushort?> ror = a =>
        {
            byte op = ReadOperand(a);
            int carryBit = GetFlag(CarryFlag) ? 128 : 0;
            int val = (op >> 1) | carryBit;
            SetFlag(CarryFlag, (op & 1) != 0);
            WriteOperand(a, SetNz(val));
        };
        table[0x6A] = new(ror, AddrMode.Implied, 2);
        table[0x66] = new(ror, AddrMode.ZeroPage, 5);
        table[0x76] = new(ror, AddrMode.ZeroPageX, 6);
        table[0x6E] = new(ror, AddrMode.Absolute, 6);
        table[0x7E] = new(ror, AddrMode.AbsoluteX, 7);

        // ADC / SBC
        table[0x69] = new(a => Adc(ReadOperand(a)), AddrMode.Immediate, 2);
        table[0x65] = new(a => Adc(ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0x75] = new(a => Adc(ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0x6D] = new(a => Adc(ReadOperand(a)), AddrMode.Absolute, 4);
        table[0x7D] = new(a => Adc(ReadOperand(a)), AddrMode.AbsoluteX, 5);
        table[0x79] = new(a => Adc(ReadOperand(a)), AddrMode.AbsoluteY, 5);
        table[0x61] = new(a => Adc(ReadOperand(a)), AddrMode.IndirectX, 6);
        table[0x71] = new(a => Adc(ReadOperand(a)), AddrMode.IndirectY, 6);

        table[0xE9] = new(a => Sbc(ReadOperand(a)), AddrMode.Immediate, 2);
        table[0xE5] = new(a => Sbc(ReadOperand(a)), AddrMode.ZeroPage, 3);
        table[0xF5] = new(a => Sbc(ReadOperand(a)), AddrMode.ZeroPageX, 4);
        table[0xED] = new(a => Sbc(ReadOperand(a)), AddrMode.Absolute, 4);
        table[0xFD] = new(a => Sbc(ReadOperand(a)), AddrMode.AbsoluteX, 5);
        table[0xF9] = new(a => Sbc(ReadOperand(a)), AddrMode.AbsoluteY, 5);
        table[0xE1] = new(a => Sbc(ReadOperand(a)), AddrMode.IndirectX, 6);
        table[0xF1] = new(a => Sbc(ReadOperand(a)), AddrMode.IndirectY, 6);

        // CMP / CPX / CPY
        table[0xC9] = new(a => Compare(A, a), AddrMode.Immediate, 2);
        table[0xC5] = new(a => Compare(A, a), AddrMode.ZeroPage, 3);
        table[0xD5] = new(a => Compare(A, a), AddrMode.ZeroPageX, 4);
        table[0xCD] = new(a => Compare(A, a), AddrMode.Absolute, 4);
        table[0xDD] = new(a => Compare(A, a), AddrMode.AbsoluteX, 5);
        table[0xD9] = new(a => Compare(A, a), AddrMode.AbsoluteY, 5);
        table[0xC1] = new(a => Compare(A, a), AddrMode.IndirectX, 6);
        table[0xD1] = new(a => Compare(A, a), AddrMode.IndirectY, 6);

        table[0xE0] = new(a => Compare(X, a), AddrMode.Immediate, 2);
        table[0xE4] = new(a => Compare(X, a), AddrMode.ZeroPage, 3);
        table[0xEC] = new(a => Compare(X, a), AddrMode.Absolute, 4);

        table[0xC0] = new(a => Compare(Y, a), AddrMode.Immediate, 2);
        table[0xC4] = new(a => Compare(Y, a), AddrMode.ZeroPage, 3);
        table[0xCC] = new(a => Compare(Y, a), AddrMode.Absolute, 4);

        // Skokovi, potprogrami, prekidi i povratci
        table[0x4C] = new(a => { if (a.HasValue) Pc = (ushort)(a.Value - 2); }, AddrMode.Jump, 3);
        table[0x6C] = new(a => { if (a.HasValue) Pc = (ushort)(a.Value - 2); }, AddrMode.Indirect, 5);

        table[0x20] = new(a =>
        {
            PushWord((ushort)((Pc + 1) & 0xFFFF));
            if (a.HasValue)
                Pc = (ushort)(a.Value - 2);
        }, AddrMode.Jump, 6);

        table[0x60] = new(_ => Pc = (ushort)((PopWord() + 1) & 0xFFFF), AddrMode.Implied, 6); // RTS

        table[0x40] = new(_ =>
        {
            Flags = (byte)(PopByte() | BreakFlag | UnusedFlag);
            Pc = PopWord();
        }, AddrMode.Implied, 6); // RTI

        table[0x00] = new(_ =>
        {
            PushWord((ushort)((Pc + 1) & 0xFFFF));
            SetFlag(BreakFlag, true);
            PushByte((byte)(Flags | BreakFlag | UnusedFlag));
            SetFlag(InterruptFlag, true);
            Pc = _bus.ReadWord(0xFFFE);
        }, AddrMode.Implied, 7); // BRK

        // Grananja
        table[0xB0] = new(a => Branch(a, CarryFlag, true), AddrMode.Relative, 2);     // BCS
        table[0x90] = new(a => Branch(a, CarryFlag, false), AddrMode.Relative, 2);    // BCC
        table[0xF0] = new(a => Branch(a, ZeroFlag, true), AddrMode.Relative, 2);      // BEQ
        table[0xD0] = new(a => Branch(a, ZeroFlag, false), AddrMode.Relative, 2);     // BNE
        table[0x30] = new(a => Branch(a, NegativeFlag, true), AddrMode.Relative, 2);  // BMI
        table[0x10] = new(a => Branch(a, NegativeFlag, false), AddrMode.Relative, 2); // BPL
        table[0x70] = new(a => Branch(a, OverflowFlag, true), AddrMode.Relative, 2);  // BVS
        table[0x50] = new(a => Branch(a, OverflowFlag, false), AddrMode.Relative, 2); // BVC

        return table;
    }
}