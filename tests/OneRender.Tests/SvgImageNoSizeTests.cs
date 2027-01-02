using System.Collections.Generic;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Tree;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG images that state no size, and pictures named by filters on shapes with no area.</summary>
public class SvgImageNoSizeTests
{
    private const string Zero = "<svg xmlns='http://www.w3.org/2000/svg' width='0' height='0'><rect width='50' height='50' fill='#f00'/></svg>";

    [Fact]
    public void ADrawingOfZeroByZeroLoads()
    {
        var store = new ImageStore(_ => Encoding.UTF8.GetBytes(Zero));
        Assert.True(store.TryGetImage("z.svg", out var info));
        Assert.Equal((0d, 0d), ((double)info.Width, (double)info.Height));
    }

    // Chrome 148: the img is 0 by 0 until styled, and a styled size shows what the drawing holds.
    [Theory]
    [InlineData("<img src=z.svg style='display:block;width:100px;height:60px'>")]
    [InlineData("<div style='width:100px;height:60px;background:url(z.svg);background-size:100px 60px'></div>")]
    public void AStyledSizeShowsTheDrawing(string box)
    {
        RgbaImage drawn = HtmlRender.ToImage("<!DOCTYPE html><body style='margin:0'>" + box, new HtmlRenderOptions { Width = 120, Height = 80, BaseUrl = "http://a/", Resources = _ => Encoding.UTF8.GetBytes(Zero) });
        int at = ((20 * drawn.Width) + 20) * 4;
        Assert.True(drawn.Pixels[at] > 192 && drawn.Pixels[at + 1] < 64);
    }

    [Theory]
    [InlineData("background:url(z.svg) no-repeat")]
    [InlineData("background:url(z.svg);background-size:cover")]
    [InlineData("border:20px solid transparent;border-image:url(z.svg) 10")]
    public void NothingIsShownWhereOnlyTheDrawingCouldSizeIt(string style)
    {
        RgbaImage drawn = HtmlRender.ToImage("<!DOCTYPE html><body style='margin:0'><div style='width:100px;height:60px;" + style + "'></div>", new HtmlRenderOptions { Width = 120, Height = 80, BaseUrl = "http://a/", Resources = _ => Encoding.UTF8.GetBytes(Zero) });
        int at = ((10 * drawn.Width) + 10) * 4;
        Assert.True(drawn.Pixels[at + 1] > 192);
    }

    [Theory]
    [InlineData("<rect filter='url(#f)'/>")]
    [InlineData("<rect style='filter:url(#f)'/>")]
    public void AFeImageOfAShapeWithNoAreaIsAskedFor(string shape)
    {
        var asked = new List<string>();
        string html = "<!DOCTYPE html><body><svg xmlns:xlink='http://www.w3.org/1999/xlink'><filter id='f'><feImage xlink:href='p.png#foo'/></filter>" + shape + "</svg>";
        HtmlRender.ToImage(html, new HtmlRenderOptions
        {
            Width = 400,
            Height = 300,
            BaseUrl = "http://a/",
            Resources = url =>
            {
                asked.Add(url);
                return null;
            },
        });
        Assert.Contains(asked, u => u.StartsWith("http://a/p.png", System.StringComparison.Ordinal));
    }

    [Fact]
    public void AFeImageMadeByScriptAfterTheFirstFrameIsAskedFor()
    {
        const string Ns = "http://www.w3.org/2000/svg";
        var asked = new List<string>();
        var doc = MutableDocument.Parse("<!DOCTYPE html><body></body>");
        var store = new ImageStore(url =>
        {
            asked.Add(url);
            return null;
        }, "http://a/");
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Images = store };
        InteractivePage p = InteractivePage.Create(doc, options);
        p.Flush();
        var list = new DisplayList();
        var paint = new PaintOptions(400, 300) { Images = store };
        new Painter().Paint(p.Page.Fragments, list, in paint);
        MutableNode svg = doc.CreateElementNS(Ns, "svg"), filter = doc.CreateElementNS(Ns, "filter"), rect = doc.CreateElementNS(Ns, "rect"), image = doc.CreateElementNS(Ns, "feImage");
        filter.SetAttribute("id", "f");
        rect.SetAttribute("filter", "url(#f)");
        image.SetAttributeNS("http://www.w3.org/1999/xlink", "xlink:href", "p.png?q=1&r=2#foo");
        svg.AppendChild(filter);
        svg.AppendChild(rect);
        filter.AppendChild(image);
        doc.DocumentElement.LastChild.AppendChild(svg);
        p.Flush();
        new Painter().Paint(p.Page.Fragments, list, in paint);
        Assert.Contains(asked, u => u.StartsWith("http://a/p.png?q=1&r=2", System.StringComparison.Ordinal));
    }
}
