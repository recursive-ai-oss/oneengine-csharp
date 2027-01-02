using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Pixels along the edges of backgrounds: under a rounded opaque border, off the pixel grid, and in a turned circle.</summary>
public class BackgroundEdgeTests
{
    private static RgbaImage Render(string body) =>
        HtmlRender.ToImage("<!DOCTYPE html><html><body style='margin:0'>" + body, new HtmlRenderOptions { Width = 64, Height = 64 });

    private static int[] Pixels(RgbaImage img) => Array.ConvertAll(img.Pixels, b => (int)b);

    [Theory]
    [InlineData("background-color:red")]
    [InlineData("background-image:linear-gradient(red,red)")]
    public void ARoundedOpaqueBorderShowsNoFringeOfTheBackground(string background)
    {
        const string box = "<div style='width:40px;height:40px;border:5px solid green;border-radius:12px;";
        // Green under the border and red inside it, against the same box with the red held inside the padding box from the start.
        RgbaImage under = Render(box + background + "'></div>");
        RgbaImage inside = Render(box + background + ";background-clip:padding-box'></div>");
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 14; x++)
            {
                int o = ((y * 64) + x) * 4;
                Assert.Equal(Pixels(inside)[o], Pixels(under)[o]);
            }
        }
    }

    [Theory]
    [InlineData("2.25px 0", "4px 4px", 2, 4)]
    [InlineData("2.5px 0", "4px 4px", 3, 4)]
    [InlineData("0 0", "6.5px 4px", 0, 7)]
    public void AnImageDrawnOnceCoversWholePixels(string position, string size, int left, int width)
    {
        RgbaImage img = Render("<div style='width:30px;height:4px;background:linear-gradient(black,black) no-repeat;background-position:" + position + ";background-size:" + size + "'></div>");
        int[] p = Pixels(img);
        for (int x = 0; x < 30; x++)
        {
            Assert.Equal(x >= left && x < left + width ? 0 : 255, p[(64 + x) * 4]);
        }
    }

    [Fact]
    public void ATurnedCircleCoversWhatAnUnturnedOneDoes()
    {
        const string circle = "<div style='margin:8px;width:47px;height:47px;border-radius:50%;background:green;";
        Assert.Equal(Pixels(Render(circle + "'></div>")), Pixels(Render(circle + "transform:rotate(45deg)'></div>")));
    }

    // Two half-covered pixels of one color drawn over each other are not a solid pixel, so the fill runs under a solid border of its color.
    [Fact]
    public void ABackgroundUnderASolidBorderOfItsColorHasNoSeam()
    {
        RgbaImage img = Render("<div style='width:20px;height:20px;border:5px solid black;background:black;transform:translate(.5px,.5px)'></div>");
        int[] p = Pixels(img);
        for (int i = 1; i < 30; i++)
        {
            Assert.Equal(0, p[((15 * 64) + i) * 4]);
            Assert.Equal(0, p[((i * 64) + 15) * 4]);
        }
    }
}
