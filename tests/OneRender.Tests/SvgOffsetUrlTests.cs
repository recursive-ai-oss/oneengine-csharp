using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
namespace OneRender.Tests;
/// <summary>An svg element moving along the path another element of the drawing names, as that path changes (Motion Path 1 section 2.7).</summary>
public class SvgOffsetUrlTests
{
    [Fact]
    public void TheShapeIsReadWhenTheDrawingIsMadeAndAgainWhenItChanges()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0} svg{display:block} svg > rect { offset-path: url(#target); offset-distance: 50%; offset-rotate: 0deg }</style><svg><path id=target d='M150,0h-100'/><rect x=50 width=100 height=100 fill=green /></svg>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var list = new RetainedDisplayList(); var painter = new Painter(); var options = new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault() };
        string At() { p.Repaint(painter, list, options); var img = DisplayListRasterizer.Render(list.Current, 300, 150); string r = ""; foreach (int x in new[] { 10, 60, 160, 240 }) r += (img.Pixels[((50 * 300) + x) * 4] == 0 ? "g" : "."); return r; }
        p.Advance(0); var a = At();
        p.Advance(16); md.GetElementById("target").SetAttribute("d", "M100,0h-300"); p.Flush(); p.Advance(32);
        Assert.Equal("..gg", a);
        Assert.Equal("gg..", At());
    }
}
