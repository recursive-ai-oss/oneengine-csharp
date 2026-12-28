using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public sealed class SplitInlinePatchTests
{
    // A link broken over two lines, with a background placed against the whole of it, must not have every change on the page
    // painted in full.
    [Theory]
    [InlineData("#other", 1)]
    [InlineData("a", 0)]
    public void APieceOfASplitInlineIsPaintedInFullOnlyWhenItChanges(string changed, int patched)
    {
        var fonts = FontProviders.CreateDefault();
        MutableDocument md = MutableDocument.Parse("<style>body{margin:0;width:120px}a{background:linear-gradient(red,blue);color:#fff}</style>"
            + "<p><a>a link that is long enough to be broken</a></p><p id=other>0</p>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(fonts) { ViewportWidth = 400, ViewportHeight = 300 }, null);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(400, 300) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(painter, list, in options);
        list.ClearDamage();

        md.Root.QuerySelector(changed).SetAttribute("style", "color:#080");
        page.Repaint(painter, list, in options);
        Assert.Equal(patched, painter.PatchedPaints);

        var fresh = new DisplayList();
        page.Page.Paint(fresh);
        var damage = new DamageRegion();
        DisplayList.ComputeDamage(fresh, list.Current, damage);
        Assert.Equal(0, damage.Count);
    }
}
