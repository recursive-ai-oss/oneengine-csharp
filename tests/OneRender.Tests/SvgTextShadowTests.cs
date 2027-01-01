using OneRender.Image;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>An unblurred text shadow on svg text is the text painted again, fill, stroke and dashes, in the shadow's color.</summary>
public class SvgTextShadowTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0;background:#fff}svg{display:block;font:bold 40px sans-serif}</style>";

    private static byte[] Pixels(string body) => HtmlRender.ToImage(Head + body, new HtmlRenderOptions { Width = 200, Height = 80 }).Pixels[..];

    [Theory]
    [InlineData("stroke=black stroke-width=4", "fill=grey stroke=grey stroke-width=4")]
    [InlineData("fill=none stroke=black stroke-width=4", "fill=none stroke=grey stroke-width=4")]
    [InlineData("fill=none stroke=black stroke-width=2 stroke-dasharray='2, 2'", "fill=none stroke=grey stroke-width=2 stroke-dasharray='2, 2'")]
    public void AShadowPaintsWhatTheTextPaints(string text, string shadow)
    {
        byte[] actual = Pixels($"<svg width=200 height=80 style='text-shadow:grey 10px 10px'><text x=10 y=40 {text}>Hello</text></svg>");
        byte[] expected = Pixels($"<svg width=200 height=80><text x=20 y=50 {shadow}>Hello</text><text x=10 y=40 {text}>Hello</text></svg>");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ATranslucentFillCastsATranslucentShadow()
    {
        const string head = "<svg width=200 height=80 style='text-shadow:grey 10px 10px'><text x=10 y=40 ";
        Assert.Equal(Pixels(head + "fill=#ffff00 fill-opacity=0.5>Hello</text></svg>"), Pixels(head + "fill='rgba(255,255,0,0.5)'>Hello</text></svg>"));
    }
}
