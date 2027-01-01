using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS UI 4 section 3: outlines of elements inside an inline svg, drawn around their boxes.</summary>
public class InlineSvgOutlineTests
{
    private static RgbaImage Render(string css, string shapes) =>
        HtmlRender.ToImage("<!DOCTYPE html><html><head><style>" + css + "</style></head><body style='margin:0'><svg width='100' height='100' style='display:block'>" + shapes + "</svg></body></html>",
            new HtmlRenderOptions { Width = 100, Height = 100 });

    private static (int R, int G, int B) At(RgbaImage img, int x, int y)
    {
        int o = ((y * img.Width) + x) * 4;
        return (img.Pixels[o], img.Pixels[o + 1], img.Pixels[o + 2]);
    }

    private static readonly (int, int, int) Blue = (0, 0, 255);
    private static readonly (int, int, int) Green = (0, 128, 0);
    private static readonly (int, int, int) White = (255, 255, 255);

    [Fact]
    public void AnOutlineSurroundsTheShapeAtItsOffset()
    {
        RgbaImage img = Render("rect { outline: 2px solid blue; outline-offset: 3px }", "<rect x='20' y='20' width='20' height='20' fill='green'/>");
        Assert.Equal(Green, At(img, 30, 30));
        Assert.Equal(White, At(img, 18, 30));
        Assert.Equal(Blue, At(img, 15, 30));
        Assert.Equal(Blue, At(img, 16, 30));
        Assert.Equal(White, At(img, 14, 30));
        Assert.Equal(Blue, At(img, 44, 30));
    }

    [Fact]
    public void AnOutlineTakesTheElementsTransformAndColor()
    {
        RgbaImage img = Render("rect { outline: solid 2px; color: blue }", "<rect transform='translate(40 0)' x='20' y='20' width='20' height='20' fill='green'/>");
        Assert.Equal(Blue, At(img, 59, 30));
        Assert.Equal(Green, At(img, 70, 30));
        Assert.Equal(White, At(img, 19, 30));
    }

    [Fact]
    public void ATextIsOutlinedAroundItsCells()
    {
        RgbaImage plain = Render(string.Empty, "<text x='10' y='60' font-size='40' fill='green'>ll</text>");
        RgbaImage lined = Render("text { outline: 2px solid blue }", "<text x='10' y='60' font-size='40' fill='green'>ll</text>");
        Assert.Equal(White, At(plain, 9, 50));
        Assert.Equal(Blue, At(lined, 9, 50));
    }

    [Fact]
    public void AMarkWrittenByThePageCannotAddStyles()
    {
        RgbaImage img = Render(string.Empty, "<rect x='20' y='20' width='20' height='20' fill='green' data-onerender-outline='5 4 blue;fill:blue'/>");
        Assert.Equal(White, At(img, 15, 30));
        Assert.Equal(Green, At(img, 30, 30));
    }
}
