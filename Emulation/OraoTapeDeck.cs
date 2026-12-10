namespace OraoEmulator.WinForms.IO;

public sealed class OraoTapeDeck
{
    private const int Bit0HalfPeriodCycles = 180; // 360 ciklusa perioda -> X ~ 32 (< 51)
    private const int Bit1HalfPeriodCycles = 500; // 1000 ciklusa perioda -> X ~ 90 (>> 51)
    private const long MaxReadGapCycles = 64;

    private byte[] _tapeBytes = [];
    private int _startOffset;
    private int _byteIndex;
    private int _bitIndex;
    private long _phaseCycles;
    private long _lastReadCycle = -1;
    private bool _phaseHigh;

    public bool IsLoaded => _tapeBytes.Length > 0;
    public bool IsPlaying { get; private set; }
    public string TapeName { get; private set; } = string.Empty;

    public int ProgressPercent
    {
        get
        {
            int total = _tapeBytes.Length - _startOffset;
            if (total <= 0)
                return 0;

            int done = Math.Clamp(_byteIndex - _startOffset, 0, total);
            return (int)Math.Round(done * 100.0 / total);
        }
    }

    public void LoadTapFile(string filePath)
    {
        byte[] data = File.ReadAllBytes(filePath);
        if (data.Length == 0)
            throw new InvalidDataException("TAP fajl je prazan.");

        _tapeBytes = data;
        TapeName = Path.GetFileName(filePath);
        _startOffset = DetectTapeStreamStart(data);
        Rewind();
    }

    public void Play()
    {
        if (!IsLoaded)
            return;

        if (_byteIndex >= _tapeBytes.Length)
            Rewind();

        _lastReadCycle = -1;
        IsPlaying = true;
    }

    public void Stop()
    {
        IsPlaying = false;
        _lastReadCycle = -1;
    }

    public void Rewind()
    {
        IsPlaying = false;
        _byteIndex = _startOffset;
        _bitIndex = 0;
        _phaseCycles = 0;
        _phaseHigh = false;
        _lastReadCycle = -1;
    }

    public byte ReadPort(long cpuCycles)
    {
        if (!IsPlaying || _byteIndex >= _tapeBytes.Length)
            return 0xFF;

        if (_lastReadCycle < 0)
        {
            _lastReadCycle = cpuCycles;
            return _phaseHigh ? (byte)0xFF : (byte)0xBF;
        }

        long delta = cpuCycles - _lastReadCycle;
        _lastReadCycle = cpuCycles;

        // Ako CPU obrađuje bajt/ekran između dva čitanja ($87FF), ne troši cikluse narednog bita
        if (delta > 0 && delta <= MaxReadGapCycles)
        {
            _phaseCycles += delta;

            while (IsPlaying && _byteIndex < _tapeBytes.Length)
            {
                bool bitIsOne = ((_tapeBytes[_byteIndex] >> _bitIndex) & 1) != 0;
                int halfPeriod = bitIsOne ? Bit1HalfPeriodCycles : Bit0HalfPeriodCycles;

                if (_phaseCycles < halfPeriod)
                    break;

                _phaseCycles -= halfPeriod;
                _phaseHigh = !_phaseHigh;

                if (!_phaseHigh)
                {
                    _bitIndex++;
                    if (_bitIndex >= 8)
                    {
                        _bitIndex = 0;
                        _byteIndex++;
                        if (_byteIndex >= _tapeBytes.Length)
                        {
                            IsPlaying = false;
                            return 0xFF;
                        }
                    }
                }
            }
        }

        return _phaseHigh ? (byte)0xFF : (byte)0xBF;
    }

    public bool IsActivelyReading(long cpuCycles)
    {
        return IsPlaying && _lastReadCycle >= 0 && (cpuCycles - _lastReadCycle) < 20_000;
    }

    public void CheckAutoStop(long cpuCycles)
    {
        if (IsPlaying && _lastReadCycle >= 0 && ProgressPercent >= 100 && (cpuCycles - _lastReadCycle) > 250_000)
        {
            Stop();
        }
    }


    private static int DetectTapeStreamStart(byte[] data)
    {
        if (data.Length > 360 && data[0] == (byte)'h' && data[1] == 0x01 && data[2] == 0x00)
        {
            for (int i = 360; i < data.Length; i++)
            {
                if (data[i] == 0xFF)
                    return i;
            }
            return 360;
        }

        return 0;
    }
}
