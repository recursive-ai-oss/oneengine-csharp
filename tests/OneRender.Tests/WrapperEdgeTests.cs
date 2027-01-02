using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where a table's and a fieldset's borders are drawn beside their captions and legends.</summary>
public class WrapperEdgeTests
{
    private static RgbaImage Render(string body) =>
        HtmlRender.ToImage("<!DOCTYPE html><body style='margin:0'>" + body, new HtmlRenderOptions { Width = 100, Height = 220 });

    private static (byte, byte, byte) At(RgbaImage image, int x, int y)
    {
        int at = ((y * image.Width) + x) * 4;
        return (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
    }

    // CSS2 §17.4: the grid box starts where the caption's margin box ends, so a negative margin puts the border under the caption.
    [Fact]
    public void ATableBorderStartsUnderACaptionWithANegativeMargin()
    {
        RgbaImage image = Render("<div style='display:table;width:80px;border-top:16px solid red'>"
            + "<div style='display:table-caption;height:40px;margin-bottom:-16px;background:white'></div></div>");
        Assert.Equal(((byte)255, (byte)255, (byte)255), At(image, 40, 32));
        Assert.Equal(((byte)255, (byte)255, (byte)255), At(image, 40, 45));
    }

    // HTML §15.3.13: in a vertical writing mode the rendered legend sits on the block-start border and is as long as its text.
    [Theory]
    [InlineData("vertical-lr", 8)]
    [InlineData("vertical-rl", 55)]
    public void AVerticalFieldsetLeavesOutItsBorderBehindTheLegendOnly(string mode, int x)
    {
        RgbaImage image = Render("<fieldset style='margin:0;padding:0;writing-mode:" + mode + ";width:32px;height:160px;border:16px solid red'>"
            + "<legend style='padding:0;width:16px;height:auto'><div style='height:40px;width:16px'></div></legend></fieldset>");
        Assert.Equal(((byte)255, (byte)255, (byte)255), At(image, x, 30));
        Assert.Equal(((byte)255, (byte)0, (byte)0), At(image, x, 120));
    }
}
