using System.Buffers.Binary;
using System.IO;
using OneRender.Image;
using OneRender.Painting;
using Xunit;
using Rgba32 = OneImage.Rgba32;

namespace OneRender.Tests;

/// <summary>The natural size of a picture whose EXIF block gives a resolution (HTML, preferred density-corrected dimensions).</summary>
public class DensityCorrectionTests
{
    [Theory]
    [InlineData(36, 36, 2, 20, 40, 1, 20, 40)]
    [InlineData(36, 144, 2, 20, 10, 1, 20, 10)]
    [InlineData(36, 36, 2, 20, 40, 6, 40, 20)] // turned after the correction, which is of the stored picture
    [InlineData(36, 36, 2, 20, 30, 1, 10, 20)] // the pixel dimensions do not agree with the resolution
    [InlineData(36, 36, 1, 20, 40, 1, 10, 20)] // the unit is not inches
    [InlineData(36, 36, 2, 20, 0, 1, 10, 20)]
    public void TheNaturalSizeFollowsTheResolution(int x, int y, int unit, int pixelX, int pixelY, int orientation, int width, int height)
    {
        byte[] file = Jpeg(x, y, unit, pixelX, pixelY, orientation);
        var store = new ImageStore(_ => file);
        Assert.True(store.TryGetImage("a.jpg", out ImageInfo info));
        Assert.Equal((width, height), (info.Width, info.Height));
    }

    [Fact]
    public void AnSvgImageWithoutASizeTakesTheCorrectedOne()
    {
        // Stored 10 by 20 pixels; the resolution makes it 20 by 40, and by 10 by 40 with unequal ones.
        foreach ((int x, int width) in new[] { (36, 20), (72, 10) })
        {
            byte[] file = Jpeg(x, 36, 2, width, 40, 1);
            RgbaImage drawn = HtmlRender.ToImage(
                "<!DOCTYPE html><body style='margin:0'><svg width='60' height='60' style='display:block'><image href='a.jpg'/></svg>",
                new HtmlRenderOptions { Width = 60, Height = 60, Resources = _ => file });
            Assert.True(Dark(drawn, width - 2, 38));
            Assert.False(Dark(drawn, width + 2, 38));
            Assert.False(Dark(drawn, width - 2, 42));
        }

        static bool Dark(RgbaImage image, int x, int y) => image.Pixels[(y * image.Width * 4) + (x * 4)] < 128;
    }

    // A 10 by 20 JPEG with an EXIF APP1 segment right after SOI: IFD0 and, after it, the Exif IFD and the two resolutions.
    private static byte[] Jpeg(int x, int y, int unit, int pixelX, int pixelY, int orientation)
    {
        OneImage.Image img = OneImage.Image.FromPixels<Rgba32>(new Rgba32[200], 10, 20);
        using var ms = new MemoryStream();
        img.Save(ms, OneImage.JpegFormat.Instance);
        byte[] jpeg = ms.ToArray();

        const int First = 8, Entries = 5, Exif = First + 2 + (Entries * 12) + 4, Values = Exif + 2 + (2 * 12) + 4;
        byte[] tiff = new byte[Values + 16];
        "II*\0"u8.CopyTo(tiff);
        Put32(tiff, 4, First);
        Put16(tiff, First, Entries);
        Entry(First + 2, 0x0112, 3, orientation);
        Entry(First + 14, 0x011A, 5, Values);
        Entry(First + 26, 0x011B, 5, Values + 8);
        Entry(First + 38, 0x0128, 3, unit);
        Entry(First + 50, 0x8769, 4, Exif);
        Put16(tiff, Exif, 2);
        Entry(Exif + 2, 0xA002, 3, pixelX);
        Entry(Exif + 14, 0xA003, 4, pixelY);
        Put32(tiff, Values, x);
        Put32(tiff, Values + 4, 1);
        Put32(tiff, Values + 8, y);
        Put32(tiff, Values + 12, 1);

        int length = 2 + 6 + tiff.Length;
        byte[] head = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0];
        return [.. jpeg.AsSpan(0, 2), .. head, .. tiff, .. jpeg.AsSpan(2)];

        void Entry(int at, int tag, int type, int value)
        {
            Put16(tiff, at, tag);
            Put16(tiff, at + 2, type);
            Put32(tiff, at + 4, 1);
            if (type == 3)
            {
                Put16(tiff, at + 8, value);
            }
            else
            {
                Put32(tiff, at + 8, value);
            }
        }

        static void Put16(byte[] to, int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(to.AsSpan(at), (ushort)value);

        static void Put32(byte[] to, int at, int value) => BinaryPrimitives.WriteUInt32LittleEndian(to.AsSpan(at), (uint)value);
    }
}
