using System.Linq;
using OneRender.Image;
using OneRender.Layout;
using OneRender.Style;
using OneRender.TestSupport;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// Where annotations may reach: under a block's last line, past text beside the column, and around fixed-width spaces (CSS Ruby 1 sections 3.2 and 3.6).
public class RubyOverflowTests
{
    private static double Measure(string body, string id, bool width = false, string font = "Liberation Sans")
    {
        Pipeline p = Pipeline.FromHtml("<!DOCTYPE html><html><head><meta charset=utf-8><style>body{margin:0;font:16px " + font + "}</style></head><body>" + body + "</body></html>", 800, 600);
        var f = new FragmentTree(p.Boxes);
        new BlockLayoutEngine().Layout(p.Boxes, new LayoutInput(800, double.NaN, FontProviders.ForCurrentThread()), f);
        Assert.True(f.TryGetBorderBox(p.Document.GetElementById(id), out Rect r));
        return width ? r.Width : r.Height;
    }

    [Theory]
    [InlineData(100, 150)]
    [InlineData(150, 170)]
    public void AnAnnotationUnderTheLastLineUsesTheBottomPaddingBeforeTheBlockGrows(int annotation, int height)
    {
        string html = "<!DOCTYPE html><style>#f{float:left;width:100px;height:100px}#c{padding-bottom:50px;line-height:20px;background:#ff0}ruby{ruby-position:under}"
            + "ruby>div{display:inline-block;width:20px;height:20px}rt>div{display:inline-block;width:50px;height:" + annotation + "px}</style>"
            + "<div id=f></div><div id=c> <ruby> <div></div> <rt> <div></div> </rt> </ruby> <br clear=all> </div>";
        byte[] pixels = HtmlRender.ToImage(html, new HtmlRenderOptions { Width = 400, Height = 300 }).Pixels.AsSpan().ToArray();

        // The rows of the yellow block, read in a column nothing else reaches.
        int rows = Enumerable.Range(0, 300).Count(y => pixels[(((y * 400) + 300) * 4) + 2] == 0);
        Assert.Equal(height, rows);
    }

    [Theory]
    [InlineData("XYZ <ruby><rb>ABC</rb><rb>DEF</rb></ruby> XYZ")]
    [InlineData("XYZ <ruby><rb><span>ABC</span></rb><rb>DEF</rb></ruby> XYZ")]
    public void TheTextBeforeAColumnKernsWithItsFirstBase(string body)
    {
        // A space kerns with the A after it in this font, ruby or not.
        string Boxed(string inner) => "<div id=t style=display:inline-block>" + inner + "</div>";
        double plain = Measure(Boxed("XYZ ABCDEF XYZ"), "t", width: true, font: "Liberation Serif");
        Assert.Equal(plain, Measure(Boxed(body), "t", width: true, font: "Liberation Serif"), 0.05);
    }

    [Fact]
    public void AVerticalColumnOverhangsSpacesAsAHorizontalOneDoes()
    {
        string Line(string mode) => "<style>span{writing-mode:" + mode + ";display:inline-block}ruby{ruby-overhang:spaces}</style>"
            + "<span id=s>a\u3000<ruby>i<rt>mmmmmm</rt></ruby>\u3000a</span>";
        Assert.Equal(Measure(Line("horizontal-tb"), "s", width: true), Measure(Line("vertical-rl"), "s"), 3);
    }

    [Fact]
    public void AFixedWidthSpaceAtTheEdgeOfABaseStaysInIt()
    {
        string Line(string space) => "<span id=s><ruby>" + space + "a" + space + "<rt>i</rt></ruby></span>";
        Assert.Equal(Measure(Line("<span style='display:inline-block;width:8px'></span>"), "s", width: true), Measure(Line("\u2002"), "s", width: true), 3);
    }

    [Fact]
    public void ColumnsOnBothSidesOfOneCharacterShareItsWidth()
    {
        const string Ruby = "<ruby style='font-size:40px'>x<rt>mmmmmmmm</rt></ruby>";
        double one = Measure("<span id=s>" + Ruby + "</span>", "s", width: true);
        // Each column reaches half way over the character between them, so the three together take two columns.
        Assert.Equal(2 * one, Measure("<span id=s>" + Ruby + "." + Ruby + "</span>", "s", width: true), 1);
    }
}
