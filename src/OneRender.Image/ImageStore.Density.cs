using System.Buffers.Binary;
using OneRender.Painting;
using OneRender.Style;

namespace OneRender.Image;

public sealed partial class ImageStore
{
    // HTML, "preferred density-corrected dimensions": a picture whose EXIF block gives a resolution in pixels per inch, and the size in
    // pixels that this resolution makes of the stored one, has that size as its natural size. Null when the block does not say so.
    private static (int Width, int Height)? PreferredSize(ReadOnlySpan<byte> exif, int width, int height)
    {
        if (exif.StartsWith("Exif\0\0"u8))
        {
            exif = exif[6..];
        }

        if (exif.Length < 8 || !(exif.StartsWith("II"u8) || exif.StartsWith("MM"u8)))
        {
            return null;
        }

        bool little = exif[0] == 'I';
        double x = 0, y = 0;
        uint unit = 0, directory = 0, w = 0, h = 0;
        Read(exif, U32(exif, 4, little), little, first: true, ref x, ref y, ref unit, ref directory, ref w, ref h);
        Read(exif, directory, little, first: false, ref x, ref y, ref unit, ref directory, ref w, ref h);
        return unit == 2 && x > 0 && y > 0 && w is > 0 and <= int.MaxValue && h is > 0 and <= int.MaxValue && width * 72d / x == w && height * 72d / y == h
            ? ((int)w, (int)h)
            : null;

        static void Read(ReadOnlySpan<byte> tiff, uint at, bool little, bool first, ref double x, ref double y, ref uint unit, ref uint directory, ref uint w, ref uint h)
        {
            if (at == 0 || at > (uint)tiff.Length - 2)
            {
                return;
            }

            int count = U16(tiff, (int)at, little);
            for (int i = 0, entry = (int)at + 2; i < count && entry <= tiff.Length - 12; i++, entry += 12)
            {
                int tag = U16(tiff, entry, little), type = U16(tiff, entry + 2, little);
                uint value = type == 3 ? U16(tiff, entry + 8, little) : U32(tiff, entry + 8, little);
                bool whole = type is 3 or 4;
                switch (tag)
                {
                    case 0x011A when first && type == 5:
                        x = Ratio(tiff, value, little);
                        break;
                    case 0x011B when first && type == 5:
                        y = Ratio(tiff, value, little);
                        break;
                    case 0x0128 when first && whole:
                        unit = value;
                        break;
                    case 0x8769 when first && type is 4 or 13:
                        directory = value;
                        break;
                    case 0xA002 when !first && whole:
                        w = value;
                        break;
                    case 0xA003 when !first && whole:
                        h = value;
                        break;
                }
            }
        }

        static double Ratio(ReadOnlySpan<byte> tiff, uint at, bool little)
        {
            if (tiff.Length < 8 || at > (uint)tiff.Length - 8)
            {
                return 0;
            }

            uint over = U32(tiff, (int)at + 4, little);
            return over == 0 ? 0 : (double)U32(tiff, (int)at, little) / over;
        }

        static ushort U16(ReadOnlySpan<byte> tiff, int at, bool little) =>
            little ? BinaryPrimitives.ReadUInt16LittleEndian(tiff[at..]) : BinaryPrimitives.ReadUInt16BigEndian(tiff[at..]);

        static uint U32(ReadOnlySpan<byte> tiff, int at, bool little) =>
            little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[at..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[at..]);
    }

    // How many of the picture's own pixels one unit of its natural size is, along each axis.
    internal (float X, float Y) PixelsPerNaturalUnit(ImageHandle handle)
    {
        lock (_gate)
        {
            return _sources.TryGetValue(handle.Value, out Source? source) && source.Preferred is { } size
                ? ((float)(source.Width / (double)size.Width), (float)(source.Height / (double)size.Height))
                : (1f, 1f);
        }
    }
}
