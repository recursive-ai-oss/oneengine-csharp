using System;
using System.Numerics;
using OneRender.Image;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>An image placed pixel for pixel is copied row by row; the values are those sampling it gives, to the bit.</summary>
public class ImageCopyRowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACopiedRowEqualsASampledOne(bool smooth)
    {
        var rng = new Random(5);
        byte[] bytes = new byte[37 * 23 * 4];
        rng.NextBytes(bytes);
        for (int p = 3; p < bytes.Length; p += 4)
        {
            bytes[p] = (p / 4 % 4) switch { 0 => 0, 1 => 255, _ => bytes[p] };
        }

        var image = new RgbaImage(37, 23, bytes);
        foreach (RectF source in new[] { default, new RectF(3, 2, 20, 11), new RectF(36, 22, 1, 1) })
        {
            foreach ((int tx, int ty) in new[] { (0, 0), (7, -4), (-13, 9) })
            {
                var copied = new ImageSamplerBrush(image, source, Matrix3x2.CreateTranslation(tx, ty), smooth, (2, 1));
                var sampled = new ImageSamplerBrush(image, source, Matrix3x2.CreateTranslation(tx, ty), smooth, (2, 1)) { AlwaysSample = true };
                float[] a = new float[60 * 4], b = new float[60 * 4];
                for (int y = -12; y < 40; y++)
                {
                    copied.FillRow(-15, y, a);
                    sampled.FillRow(-15, y, b);
                    for (int i = 0; i < a.Length; i++)
                    {
                        Assert.True(BitConverter.SingleToInt32Bits(a[i]) == BitConverter.SingleToInt32Bits(b[i]), $"channel {i} of row {y}: {a[i]} for {b[i]}");
                    }
                }
            }
        }
    }
}
