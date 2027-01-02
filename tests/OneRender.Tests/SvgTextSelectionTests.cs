using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>`::selection` on the text of inline SVG (CSS Pseudo-Elements 4 section 3).</summary>
public class SvgTextSelectionTests
{
    private const string Head = "<!doctype html><style>body { font: 20px monospace; margin: 8px } ::selection { background: transparent; fill: lime; stroke: blue } .s { fill: lime; stroke: blue }</style>";
    private const string Svg = "<svg width=280 height=60><text x=10 y=40 fill=red>one <tspan>&amp;two</tspan> three</text></svg>";

    private sealed class Screen
    {
        private readonly Painter _painter = new();
        private readonly RetainedDisplayList _list = new();

        public Screen(string html)
        {
            Document = MutableDocument.Parse(Head + html);
            Page = InteractivePage.Create(Document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 120, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        }

        public MutableDocument Document { get; }

        public InteractivePage Page { get; }

        public byte[] Draw()
        {
            Page.Repaint(_painter, _list, new PaintOptions(300, 120) { Fonts = FontProviders.CreateDefault(), Scroll = Page.Page.Scroll });
            return DisplayListRasterizer.Render(_list.Current, 300, 120, new RasterOptions { Background = PaintColor.White }).Pixels;
        }
    }

    private static byte[] Draw(string svg) => new Screen("<body>" + svg).Draw();

    [Fact]
    public void SelectedCharactersTakeTheRulesPaintsAndFollowTheSelection()
    {
        var screen = new Screen("<body>" + Svg);
        byte[] plain = screen.Draw();
        MutableNode text = screen.Document.Root.QuerySelector("text");
        MutableNode first = text.FirstChild, middle = text.FirstChild.NextSibling.FirstChild;

        Assert.True(screen.Page.SetBaseAndExtent(first, 1, middle, 2));
        Assert.Equal(Draw(Svg.Replace("one <tspan>&amp;two</tspan>", "o<tspan class=s>ne </tspan><tspan><tspan class=s>&amp;t</tspan>wo</tspan>", StringComparison.Ordinal)), screen.Draw());

        // Both ends move inside the drawing.
        Assert.True(screen.Page.SetBaseAndExtent(middle, 1, middle, 3));
        Assert.Equal(Draw(Svg.Replace("&amp;two", "&amp;<tspan class=s>tw</tspan>o", StringComparison.Ordinal)), screen.Draw());

        Assert.True(screen.Page.SetBaseAndExtent(middle, 1, middle, 1));
        Assert.Equal(plain, screen.Draw());
    }
}
