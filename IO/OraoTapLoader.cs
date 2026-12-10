using System.Text;

namespace OraoEmulator.WinForms.IO;

public enum OraoTapType
{
    Basic,
    ObjectCode
}

public sealed record OraoTapProgram(
    OraoTapType Type,
    string Name,
    string BasicText,
    ushort StartAddress,
    byte[] ObjectBytes);

public static class OraoTapLoader
{
    private static readonly byte[] BasicBlockMarker = [0x7F, 0x1B, 0x1B, 0x1B, 0x1B, (byte)'B'];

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
            return new OraoTapProgram(OraoTapType.Basic, name, basicText, 0, Array.Empty<byte>());
        }

        if (typeByte == (byte)'O')
        {
            ushort startAddr = (ushort)(data[14] | (data[15] << 8));
            ushort byteCount = (ushort)(data[16] | (data[17] << 8));
            byte[] objBytes = ExtractObjectBytes(data, byteCount);
            return new OraoTapProgram(OraoTapType.ObjectCode, name, string.Empty, startAddr, objBytes);
        }

        throw new InvalidDataException($"Nepoznat tip TAP programa: 0x{typeByte:X2}.");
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

    private static byte[] ExtractObjectBytes(ReadOnlySpan<byte> data, ushort byteCount)
    {
        byte expectedBl = (byte)((byteCount & 0xFF) < 255 ? (byteCount & 0xFF) + 1 : 0);
        byte expectedBh = (byte)(((byteCount >> 8) & 0xFF) < 255 ? ((byteCount >> 8) & 0xFF) + 1 : 0);
        byte[] kodMarker = [0x7F, expectedBl, expectedBh];

        int idx = data.LastIndexOf(kodMarker);
        if (idx >= 0 && idx + 3 + byteCount <= data.Length)
        {
            return data.Slice(idx + 3, byteCount).ToArray();
        }

        // Fallback: poslednjih byteCount bajtova
        if (data.Length >= byteCount)
        {
            return data[^byteCount..].ToArray();
        }

        throw new InvalidDataException("TAP fajl je skraćen i ne sadrži kompletan objektni kod.");
    }
}