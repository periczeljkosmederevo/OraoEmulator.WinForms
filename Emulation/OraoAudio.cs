using System.Runtime.InteropServices;

namespace OraoEmulator.WinForms.Emulation;

public sealed class OraoAudio : IDisposable
{
    public const int SampleRate = 44100;
    public const double CpuClockHz = 1_000_000.0;
    private const double CyclesPerSample = CpuClockHz / SampleRate;
    private const int BufferCount = 6;
    private const int MaxSamplesPerFrame = 2048;
    private const double Amplitude = 7000.0;

    private const int WaveMapper = -1;
    private const int WaveFormatPcm = 1;
    private const int WhdrDone = 0x00000001;
    private const int WhdrPrepared = 0x00000002;

    private readonly List<(long Cycle, bool Level)> _toggleEvents = new(256);
    private readonly WaveSlot[] _slots = new WaveSlot[BufferCount];

    private IntPtr _hWaveOut;
    private bool _initialized;
    private bool _speakerLevel;
    private bool _renderLevel;
    private double _prevX;
    private double _prevY;
    private int _nextSlot;
    private bool _disposed;

    public bool Enabled { get; set; } = true;

    public OraoAudio()
    {
        TryInitWaveOut();
    }

    public void Reset()
    {
        _toggleEvents.Clear();
        _speakerLevel = false;
        _renderLevel = false;
        _prevX = 0;
        _prevY = 0;
    }

    public void ToggleSpeaker(long cpuCycle)
    {
        _speakerLevel = !_speakerLevel;
        if (Enabled && _initialized)
        {
            _toggleEvents.Add((cpuCycle, _speakerLevel));
        }
    }

    public void RenderFrame(long frameStartCycle, long frameEndCycle)
    {
        if (!_initialized || !Enabled || frameEndCycle <= frameStartCycle)
        {
            _toggleEvents.Clear();
            _renderLevel = _speakerLevel;
            return;
        }

        double totalCycles = frameEndCycle - frameStartCycle;
        int sampleCount = Math.Clamp((int)Math.Round(totalCycles / CyclesPerSample), 1, MaxSamplesPerFrame);

        WaveSlot slot = _slots[_nextSlot];
        if (!slot.IsAvailable())
        {
            // Svi baferi su još u reprodukciji — preskoči frejm da latencija ne raste
            _toggleEvents.Clear();
            _renderLevel = _speakerLevel;
            return;
        }

        int eventIndex = 0;
        int eventCount = _toggleEvents.Count;

        for (int i = 0; i < sampleCount; i++)
        {
            double winStart = frameStartCycle + i * CyclesPerSample;
            double winEnd = winStart + CyclesPerSample;

            // Integracija 1-bitnog pravougaonog signala unutar prozora jednog sempla
            double cursor = winStart;
            double highCycles = 0.0;

            while (eventIndex < eventCount && _toggleEvents[eventIndex].Cycle < winEnd)
            {
                long evCycle = _toggleEvents[eventIndex].Cycle;
                if (evCycle > cursor)
                {
                    if (_renderLevel)
                        highCycles += evCycle - cursor;
                    cursor = evCycle;
                }

                _renderLevel = _toggleEvents[eventIndex].Level;
                eventIndex++;
            }

            if (winEnd > cursor && _renderLevel)
            {
                highCycles += winEnd - cursor;
            }

            double duty = (highCycles / CyclesPerSample) * 2.0 - 1.0; // [-1.0, +1.0]
            double x = duty * Amplitude;

            // Jednostavan DC-blocker (high-pass) filter da membrana ne krcka kad zvuk stane
            double y = x - _prevX + 0.995 * _prevY;
            _prevX = x;
            _prevY = y;

            int pcm = (int)Math.Clamp(y, short.MinValue, short.MaxValue);
            slot.Samples[i] = (short)pcm;
        }

        _toggleEvents.Clear();
        _renderLevel = _speakerLevel;

        QueueSlot(slot, sampleCount * sizeof(short));
        _nextSlot = (_nextSlot + 1) % BufferCount;
    }

    private void TryInitWaveOut()
    {
        var format = new WaveFormatEx
        {
            wFormatTag = WaveFormatPcm,
            nChannels = 1,
            nSamplesPerSec = SampleRate,
            wBitsPerSample = 16,
            nBlockAlign = 2,
            nAvgBytesPerSec = SampleRate * 2,
            cbSize = 0
        };

        int result = waveOutOpen(out _hWaveOut, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0);
        if (result != 0 || _hWaveOut == IntPtr.Zero)
        {
            _hWaveOut = IntPtr.Zero;
            _initialized = false;
            return;
        }

        for (int i = 0; i < BufferCount; i++)
        {
            _slots[i] = new WaveSlot(MaxSamplesPerFrame);
        }

        _initialized = true;
    }

    private void QueueSlot(WaveSlot slot, int byteLength)
    {
        if (slot.Prepared)
        {
            waveOutUnprepareHeader(_hWaveOut, ref slot.Header, Marshal.SizeOf<WaveHdr>());
            slot.Prepared = false;
        }

        slot.Header = new WaveHdr
        {
            lpData = slot.PinnedSamples.AddrOfPinnedObject(),
            dwBufferLength = (uint)byteLength,
            dwFlags = 0
        };

        int headerSize = Marshal.SizeOf<WaveHdr>();
        if (waveOutPrepareHeader(_hWaveOut, ref slot.Header, headerSize) == 0)
        {
            slot.Prepared = true;
            waveOutWrite(_hWaveOut, ref slot.Header, headerSize);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_initialized && _hWaveOut != IntPtr.Zero)
        {
            waveOutReset(_hWaveOut);
            int headerSize = Marshal.SizeOf<WaveHdr>();

            foreach (WaveSlot slot in _slots)
            {
                if (slot is null)
                    continue;

                if (slot.Prepared)
                {
                    waveOutUnprepareHeader(_hWaveOut, ref slot.Header, headerSize);
                    slot.Prepared = false;
                }

                slot.Dispose();
            }

            waveOutClose(_hWaveOut);
            _hWaveOut = IntPtr.Zero;
            _initialized = false;
        }
    }

    private sealed class WaveSlot : IDisposable
    {
        public readonly short[] Samples;
        public GCHandle PinnedSamples;
        public WaveHdr Header;
        public bool Prepared;

        public WaveSlot(int maxSamples)
        {
            Samples = new short[maxSamples];
            PinnedSamples = GCHandle.Alloc(Samples, GCHandleType.Pinned);
        }

        public bool IsAvailable() => !Prepared || (Header.dwFlags & WhdrDone) != 0;

        public void Dispose()
        {
            if (PinnedSamples.IsAllocated)
                PinnedSamples.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(out IntPtr hWaveOut, int uDeviceId, ref WaveFormatEx lpFormat, IntPtr dwCallback, IntPtr dwInstance, int fdwOpen);

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr hWaveOut, ref WaveHdr lpWaveHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr hWaveOut, ref WaveHdr lpWaveHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, ref WaveHdr lpWaveHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr hWaveOut);
}