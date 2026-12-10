using System.Text;

namespace OraoEmulator.WinForms.IO;

public enum OraoTapType
{
    Basic,
    ObjectCode
}

public sealed record OraoTapSegment(
    string Name,
    ushort StartAddress,
    byte[] Bytes);

public sealed record OraoTapProgram(
    OraoTapType Type,
    string Name,
    string BasicText,
    ushort StartAddress,
    byte[] ObjectBytes,
    IReadOnlyList<OraoTapSegment> Segments,
    ushort? AutoStartAddress);

public static class OraoTapLoader
{
    private static readonly byte[] BasicBlockMarker = [0x7F, 0x1B, 0x1B, 0x1B, 0x1B, (byte)'B'];
    private static readonly byte[] ObjectBlockMarker = [0x7F, 0x1B, 0x1B, 0x1B, 0x1B, (byte)'O'];

    private const byte BasicLnkToken = 0xC9;

    public static OraoTapProgram LoadFromFile(string filePath)
    {
        byte[] data = File.ReadAllBytes(filePath);
        return Parse(data, Path.GetFileNameWithoutExtension(filePath));
    }

    public static OraoTapProgram Parse(ReadOnlySpan<byte> data, string fallbackName = "PROGRAM")
    {
        if (data.Length < 18 || data[0] != (byte)'h' || data[1] != 0x01 || data[2] != 0x00)
        {
            throw new InvalidDataException("Fajl nema validno ORAO TAP zaglavlje ('h' 01 00).");
        }

        string name = Encoding.ASCII.GetString(data.Slice(3, 10)).Trim();
        if (string.IsNullOrEmpty(name))
            name = fallbackName;

        byte typeByte = data[13];
        if (typeByte == (byte)'B')
        {
            string basicText = ExtractBasicText(data);
            return new OraoTapProgram(
                OraoTapType.Basic,
                name,
                basicText,
                0,
                Array.Empty<byte>(),
                Array.Empty<OraoTapSegment>(),
                null);
        }

        if (typeByte == (byte)'O')
        {
            List<OraoTapSegment> segments = ExtractAllObjectSegments(data, fallbackName);
            if (segments.Count == 0)
            {
                ushort startAddr = (ushort)(data[14] | (data[15] << 8));
                ushort byteCount = (ushort)(data[16] | (data[17] << 8));
                byte[] objBytes = ExtractObjectBytes(data, 0, byteCount);
                segments.Add(new OraoTapSegment(name, startAddr, objBytes));
            }

            OraoTapSegment primary = segments[^1];
            ushort? autoStart = TryDetectAutoStartAddress(segments);

            return new OraoTapProgram(
                OraoTapType.ObjectCode,
                name,
                string.Empty,
                primary.StartAddress,
                primary.Bytes,
                segments,
                autoStart);
        }

        throw new InvalidDataException($"Nepoznat tip TAP programa: 0x{typeByte:X2}.");
    }

    private static List<OraoTapSegment> ExtractAllObjectSegments(ReadOnlySpan<byte> data, string fallbackName)
    {
        var segments = new List<OraoTapSegment>();
        int searchPos = 0;

        while (searchPos < data.Length)
        {
            int idx = data[searchPos..].IndexOf(ObjectBlockMarker);
            if (idx < 0)
                break;

            int headerOffset = searchPos + idx;
            // Struktura bloka: [0..5]=7F 1B 1B 1B 1B 'O', [6..15]=Ime (10 B), [16]=00, [17..18]=StartAddr, [19..20]=ByteCount
            if (headerOffset + 21 > data.Length)
                break;

            string segName = Encoding.ASCII.GetString(data.Slice(headerOffset + 6, 10)).Trim();
            if (string.IsNullOrEmpty(segName))
                segName = fallbackName;

            ushort startAddr = (ushort)(data[headerOffset + 17] | (data[headerOffset + 18] << 8));
            ushort byteCount = (ushort)(data[headerOffset + 19] | (data[headerOffset + 20] << 8));

            int dataSearchStart = headerOffset + 21;
            byte[] objBytes = ExtractObjectBytes(data, dataSearchStart, byteCount, out int nextOffset);
            segments.Add(new OraoTapSegment(segName, startAddr, objBytes));

            searchPos = nextOffset > dataSearchStart ? nextOffset : dataSearchStart;
        }

        return segments;
    }

    private static ushort? TryDetectAutoStartAddress(IReadOnlyList<OraoTapSegment> segments)
    {
        foreach (OraoTapSegment seg in segments)
        {
            // Zero-Page autostart blok (npr. $0000 sa :LMEM "...":LNK 5768)
            if (seg.StartAddress == 0x0000 || seg.Bytes.Length <= 256)
            {
                ushort? lnk = FindLnkTokenAddress(seg.Bytes);
                if (lnk.HasValue && lnk.Value > 0)
                    return lnk.Value;
            }
        }

        return null;
    }

    private static ushort? FindLnkTokenAddress(ReadOnlySpan<byte> bytes)
    {
        for (int i = 0; i < bytes.Length - 1; i++)
        {
            if (bytes[i] != BasicLnkToken)
                continue;

            int j = i + 1;
            while (j < bytes.Length && bytes[j] == (byte)' ')
                j++;

            int value = 0;
            int digits = 0;
            while (j < bytes.Length && bytes[j] >= (byte)'0' && bytes[j] <= (byte)'9')
            {
                value = value * 10 + (bytes[j] - (byte)'0');
                digits++;
                j++;
            }

            if (digits > 0 && value <= 0xFFFF)
                return (ushort)value;
        }

        return null;
    }

    private static string ExtractBasicText(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder();
        int searchPos = 0;

        while (searchPos < data.Length)
        {
            int idx = data[searchPos..].IndexOf(BasicBlockMarker);
            if (idx < 0)
                break;

            int blockStart = searchPos + idx;
            int payloadStart = blockStart + 17; // 6 (marker+'B') + 10 (ime) + 1 (broj bloka)
            if (payloadStart >= data.Length)
                break;

            int maxBlockEnd = Math.Min(blockStart + 256, data.Length);
            int payloadEnd = payloadStart;

            // Blok se završava na max 256 bajtova ili pre niza 0xFF bajtova
            while (payloadEnd < maxBlockEnd)
            {
                if (data[payloadEnd] == 0xFF &&
                    payloadEnd + 3 < data.Length &&
                    data[payloadEnd + 1] == 0xFF &&
                    data[payloadEnd + 2] == 0xFF &&
                    data[payloadEnd + 3] == 0xFF)
                {
                    break;
                }
                payloadEnd++;
            }

            for (int i = payloadStart; i < payloadEnd; i++)
            {
                byte b = data[i];
                if (b == 0x1A || b == 0x00) // SUB / NUL kraj teksta
                {
                    return NormalizeBasicNewLines(sb.ToString());
                }

                sb.Append((char)b);
            }

            searchPos = payloadEnd;
        }

        return NormalizeBasicNewLines(sb.ToString());
    }

    private static string NormalizeBasicNewLines(string raw)
    {
        return raw.Replace("\r\n", "\r").Replace("\n", "\r").TrimEnd('\r', ' ');
    }

    private static byte[] ExtractObjectBytes(ReadOnlySpan<byte> data, int searchStart, ushort byteCount)
    {
        return ExtractObjectBytes(data, searchStart, byteCount, out _);
    }

    private static byte[] ExtractObjectBytes(ReadOnlySpan<byte> data, int searchStart, ushort byteCount, out int nextOffset)
    {
        byte expectedBl = (byte)((byteCount & 0xFF) < 255 ? (byteCount & 0xFF) + 1 : 0);
        byte expectedBh = (byte)(((byteCount >> 8) & 0xFF) < 255 ? ((byteCount >> 8) & 0xFF) + 1 : 0);
        byte[] kodMarker = [0x7F, expectedBl, expectedBh];

        if (searchStart < data.Length)
        {
            int relIdx = data[searchStart..].IndexOf(kodMarker);
            if (relIdx >= 0)
            {
                int payloadStart = searchStart + relIdx + 3;
                if (payloadStart + byteCount <= data.Length)
                {
                    nextOffset = payloadStart + byteCount;
                    return data.Slice(payloadStart, byteCount).ToArray();
                }
            }
        }

        // Fallback: poslednjih byteCount bajtova
        if (data.Length >= byteCount)
        {
            nextOffset = data.Length;
            return data[^byteCount..].ToArray();
        }

        throw new InvalidDataException("TAP fajl je skraćen i ne sadrži kompletan objektni kod.");
    }
}