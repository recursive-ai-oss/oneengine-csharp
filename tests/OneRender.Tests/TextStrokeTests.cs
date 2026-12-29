using OneRender.Image;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>-webkit-text-stroke on HTML text (Compatibility Standard) and its order against the fill (paint-order, SVG 2 section 13.8).</summary>
public class TextStrokeTests
{
    private const string Style = "font:100px Liberation Sans;color:#00f;-webkit-text-stroke:8px #f00";

    private static (int Red, int Blue) Count(string extra)
    {
        RgbaImage img = HtmlRender.ToImage(
            "<!DOCTYPE html><html><body style='margin:0'><div style='" + Style + ";" + extra + "'>Il</div>",
            new HtmlRenderOptions { Width = 160, Height = 130 });
        int red = 0, blue = 0;
        for (int o = 0; o < img.Pixels.Length; o += 4)
        {
            (int r, int g, int b) = (img.Pixels[o], img.Pixels[o + 1], img.Pixels[o + 2]);
            red += r > 200 && g < 60 && b < 60 ? 1 : 0;
            blue += b > 200 && r < 60 && g < 60 ? 1 : 0;
        }

        return (red, blue);
    }

    [Fact]
    public void StrokeIsPaintedOverTheFill()
    {
        (int red, int blue) = Count("paint-order:normal");
        (int redUnder, int blueUnder) = Count("paint-order:stroke");
        Assert.True(red > redUnder && blueUnder > blue, red + "," + blue + " then " + redUnder + "," + blueUnder);
        Assert.True(redUnder > 0);
    }

    [Fact]
    public void ZeroWidthDrawsNoStroke() => Assert.Equal(0, Count("-webkit-text-stroke-width:0").Red);

    [Fact]
    public void AStrokeAloneIsStillText()
    {
        (int red, int blue) = Count("-webkit-text-fill-color:transparent");
        Assert.True(red > 0 && blue == 0);
    }

    [Fact]
    public void TheListCarriesTheStrokeAsItsOwnItem()
    {
        HtmlPage page = HtmlPage.Create("<!DOCTYPE html><div style='" + Style + "'>Il</div>", new HtmlPageOptions(FontProviders.CreateDefault()));
        var list = new DisplayList();
        page.Paint(list);
        Assert.Equal(8, list.RequiredMinor);
    }
}
