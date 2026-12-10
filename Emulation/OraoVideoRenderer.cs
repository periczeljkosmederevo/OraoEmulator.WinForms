using System.Drawing.Imaging;

namespace OraoEmulator.WinForms.Emulation;

public static class OraoVideoRenderer
{
    public const int Width = 256;
    public const int Height = 256;

    public static void Render(ReadOnlySpan<byte> videoRam, Bitmap target, Color foreground, Color background)
    {
        var rect = new Rectangle(0, 0, Width, Height);
        BitmapData data = target.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

        unsafe
        {
            uint* pixels = (uint*)data.Scan0;
            uint fg = (uint)foreground.ToArgb();
            uint bg = (uint)background.ToArgb();

            for (int offset = 0; offset < OraoMachine.VideoRamLength; offset++)
            {
                byte b = videoRam[offset];
                int pixelIndex = offset * 8;
                int y = pixelIndex / Width;
                int xBase = pixelIndex % Width;

                for (int bit = 0; bit < 8; bit++)
                {
                    bool set = ((b >> bit) & 1) != 0;
                    pixels[y * Width + xBase + bit] = set ? fg : bg;
                }
            }
        }

        target.UnlockBits(data);
    }
}