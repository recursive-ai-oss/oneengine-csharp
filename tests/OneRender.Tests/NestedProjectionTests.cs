using System.Numerics;
using OneRender.Image;
using OneRender.Layout;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>A perspective transform inside another one (display list format 1.11).</summary>
public class NestedProjectionTests
{
    private static readonly Matrix4x4 Tilt = new(1, 0, 0, 0.002f, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);

    private static DisplayList Nest(int depth)
    {
        var list = new DisplayList();
        for (int i = 0; i < depth; i++)
        {
            list.PushTransform3D(new ItemId((ulong)i + 1), Tilt);
        }

        list.FillRect(new ItemId(1000), new RectF(0, 0, 80, 80), new PaintColor(0, 0, 1, 1));
        for (int i = 0; i < depth; i++)
        {
            list.PopTransform();
        }

        return list;
    }

    private static int Width(DisplayList list)
    {
        RgbaImage image = DisplayListRasterizer.Render(list, 100, 100, new RasterOptions());
        int width = 0;
        for (int x = 0; x < 100; x++)
        {
            width += image.Pixels[((2 * 100) + x) * 4] < 128 ? 1 : 0;
        }

        return width;
    }

    // x' = x / (1 + 0.002x), once for each projection.
    [Theory]
    [InlineData(1, 2, 69)]
    [InlineData(2, 11, 61)]
    [InlineData(4, 11, 49)]
    public void EachProjectionMapsThePlaneInsideIt(int depth, int minor, int width)
    {
        DisplayList list = Nest(depth);
        Assert.Equal(minor, list.RequiredMinor);
        Assert.InRange(Width(list), width - 1, width + 1);
    }

    [Fact]
    public void ADeepNestKeepsFourProjections()
    {
        DisplayList list = Nest(200);
        int projections = 0;
        for (int i = 0; i < list.Count; i++)
        {
            projections += list[i].Kind == ItemKind.PushTransform3D ? 1 : 0;
        }

        Assert.Equal(4, projections);
        Assert.InRange(Width(list), 48, 50);
    }

    [Fact]
    public void AppendedContentKeepsTheCap()
    {
        var list = new DisplayList();
        for (int i = 0; i < 3; i++)
        {
            list.PushTransform3D(new ItemId((ulong)i + 2000), Tilt);
        }

        list.Append(Nest(3), 5UL << 40);
        for (int i = 0; i < 3; i++)
        {
            list.PopTransform();
        }

        int projections = 0;
        for (int i = 0; i < list.Count; i++)
        {
            projections += list[i].Kind == ItemKind.PushTransform3D ? 1 : 0;
        }

        Assert.Equal(4, projections);
        Assert.InRange(Width(list), 30, 49);
    }

    [Fact]
    public void APerspectiveInsideAPerspectiveIsKeptByThePainter()
    {
        const string style = "<!DOCTYPE html><style>body{margin:0;perspective:500px}.o{width:100px;height:100px;transform:rotateY(50deg);perspective:500px}"
            + ".b{width:100px;height:100px;transform:rotateY(50deg);background:blue}</style>";
        RgbaImage nested = HtmlRender.ToImage(style + "<div class=o><div class=o><div class=b></div></div></div>", new HtmlRenderOptions { Width = 200, Height = 150 });
        RgbaImage single = HtmlRender.ToImage(style + "<div class=o><div class=b></div></div>", new HtmlRenderOptions { Width = 200, Height = 150 });
        int Blue(RgbaImage image)
        {
            int n = 0;
            for (int i = 0; i < image.Pixels.Length; i += 4)
            {
                n += image.Pixels[i] < 128 ? 1 : 0;
            }

            return n;
        }

        Assert.InRange(Blue(nested), 1, Blue(single) - 500);
    }
}
