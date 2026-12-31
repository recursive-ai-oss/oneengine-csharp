using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The block of an editing host that holds the caret or the selection shows its lines whole, not cut with an ellipsis.</summary>
public class EditingHostEllipsisTests
{
    private const string Page = "<!DOCTYPE html><style>body{margin:0;font:20px/30px monospace}div{width:100px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;outline:none}"
        + "</style><div id=a contenteditable>AAAAAAAAAAAAAAAAAA<br>BBBBBBBBBBBBBBBBBB</div><div id=b contenteditable><span>CCCCCCCCCCCCCCCCCC</span></div>";

    [Fact]
    public void TheEllipsisFollowsTheCaretInRepaintsAsInAFreshPaint()
    {
        MutableDocument doc = MutableDocument.Parse(Page);
        InteractivePage p = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var painter = new Painter();
        var retained = new RetainedDisplayList();
        var options = new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault(), Scroll = p.Page.Scroll };
        p.Repaint(painter, retained, in options);
        int cut = Glyphs(retained.Current);

        MutableNode body = doc.Root.LastChild.LastChild;
        MutableNode a = body.FirstChild, b = body.LastChild;
        foreach ((MutableNode host, MutableNode text, int more) in new[] { (a, a.FirstChild, 2), (b, b.FirstChild.FirstChild, 1), (a, a.LastChild, 2) })
        {
            p.Focus(host, FocusReason.Script);
            p.CollapseSelection(text, 2);
            AssertRepaintMatches(p, painter, retained, options);
            // Each line that shows whole has one item fewer than with its text and an ellipsis.
            Assert.Equal(cut - more, Glyphs(retained.Current));
        }

        p.Blur();
        AssertRepaintMatches(p, painter, retained, options);
        Assert.Equal(cut, Glyphs(retained.Current));
    }

    private static int Glyphs(DisplayList list)
    {
        int n = 0;
        for (int i = 0; i < list.Count; i++)
        {
            n += list[i].Kind == ItemKind.GlyphRun ? 1 : 0;
        }

        return n;
    }

    private static void AssertRepaintMatches(InteractivePage p, Painter painter, RetainedDisplayList retained, PaintOptions options)
    {
        p.Repaint(painter, retained, in options);
        var full = new DisplayList();
        p.Page.Paint(full);
        Assert.Equal(Render(full), Render(retained.Current));
    }

    private static byte[] Render(DisplayList list) => DisplayListRasterizer.Render(list, 400, 300, new RasterOptions { Background = PaintColor.White }).ToPng();
}
