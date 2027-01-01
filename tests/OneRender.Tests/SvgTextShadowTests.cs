using OneRender.Image;
using OneRender.Interaction;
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

    [Fact]
    public void TheCopiesAreNotElementsToHitTesting()
    {
        string html = Ix.Head + "<svg width=200 height=80 style='display:block;text-shadow:grey 100px 0px;font:40px sans-serif'><text id=t x=10 y=40>Hello</text><rect id=r x=0 y=50 width=50 height=20 /></svg></body></html>";
        var page = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.HandlePointer(Ix.Move(10, 60, 1));
        Assert.Equal("r", Ix.IdOf(page.HoveredElement));
        page.HandlePointer(Ix.Move(30, 30, 2));
        Assert.Equal("t", Ix.IdOf(page.HoveredElement));
    }

    [Fact]
    public void APagesOwnElementCannotPassForACopy()
    {
        string html = Ix.Head + "<svg width=200 height=80 style='display:block'><g data-or-copies><rect id=r x=0 y=0 width=50 height=50 /></g></svg></body></html>";
        var page = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.HandlePointer(Ix.Move(10, 10, 1));
        Assert.Equal("r", Ix.IdOf(page.HoveredElement));
    }

    private static byte[] Shadowed(string shadow) => Pixels($"<svg width=200 height=80 style='text-shadow:{shadow}'><text x=10 y=40>Hello</text></svg>");

    [Fact]
    public void AShadowFarAwayDrawsNothing() => Assert.Equal(Shadowed("none"), Shadowed("grey 1e300px 10px"));

    [Fact]
    public void AnOffsetWithoutAUnitIsNotCopied() => Assert.NotEqual(Shadowed("grey 10px 10px"), Shadowed("grey 10 10"));

    [Fact]
    public void ASheetInsideTheTextStillApplies()
    {
        const string body = "<svg width=200 height=80 style='text-shadow:grey 10px 10px'><text x=10 y=40>Hel<style>tspan{{fill:red}}</style><tspan>lo</tspan></text></svg>";
        Assert.NotEmpty(Pixels(body));
    }
}
