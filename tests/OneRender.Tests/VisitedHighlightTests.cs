using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

// CSS Pseudo-Elements 4 section 3 with Selectors 4 section 8.3: :visited::selection paints the selection in a visited link.
public class VisitedHighlightTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSelectionOfAVisitedLinkTakesItsOwnColor(bool visited)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 60, VisitedLinks = visited ? _ => true : null };
        InteractivePage p = InteractivePage.Create(
            "<style>body{margin:0;font:40px sans-serif}a{color:black}a:visited::selection{color:lime;background:transparent}</style><a id=a href=x>MMM</a>", options);
        RecursiveAI.OneHtml.Node text = p.Page.Document.GetElementById("a").FirstChild;
        Assert.True(p.SetBaseAndExtent(text, 0, text, 3));
        var list = new RetainedDisplayList();
        p.Repaint(new Painter(), list, new PaintOptions(200, 60) { Fonts = options.Fonts });
        byte[] pixels = DisplayListRasterizer.Render(list.Current, 200, 60).Pixels;
        bool green = false;
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            green |= pixels[i] == 0 && pixels[i + 1] == 255 && pixels[i + 2] == 0;
        }

        Assert.Equal(visited, green);
    }
}
