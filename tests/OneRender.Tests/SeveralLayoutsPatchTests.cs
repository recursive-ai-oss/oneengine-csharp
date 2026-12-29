using OneRender.Painting;
using OneRender.Interaction;
using OneRender.Image;
using RecursiveAI.OneHtml;
using Xunit;
using System.Linq;

namespace OneRender.Tests;

/// <summary>
/// A script that reads geometry between its changes lays the page out more than once before the next paint: what the layouts changed is
/// added up, and the list is still patched rather than painted again.
/// </summary>
public class SeveralLayoutsPatchTests
{
    // The filler stands before what changes: a change may move less than half of the page and still be patched.
    private static readonly string Markup = "<!DOCTYPE html><style>body{margin:0;font:12px Liberation Sans}p{margin:0;height:14px}"
        + "table{border-collapse:collapse}td{border:1px solid #000;width:60px;height:14px}</style>"
        + string.Concat(Enumerable.Repeat("<p>filler", 40)) + "<table><tr><td id=t>x<td>y</table><p id=a>one<p id=b>two<p id=c>three"
        + "<p>four";

    [Theory]
    [InlineData("a", "background:#cfc", "b", "color:red")]
    [InlineData("a", "width:90px", "a", "width:70px")]
    [InlineData("b", "margin-left:5px", "c", "text-indent:8px")]
    [InlineData("c", "margin-left:9px", "a", "background:#fcc")]
    public void TwoLayoutsBetweenPaintsArePatched(string first, string one, string second, string other)
    {
        InteractivePage p = InteractivePage.Create(Markup, Options());
        var painter = new Painter();
        var retained = new RetainedDisplayList();
        var options = new PaintOptions(400, 300) { Scroll = p.Page.Scroll };
        p.Repaint(painter, retained, in options);
        for (int step = 0; step < 4; step++)
        {
            var before = new RetainedDisplayList();
            PatchAroundWholeBoxesTests.Full(p, before, in options);
            retained.ClearDamage();
            int patched = painter.PatchedPaints;
            p.SetAttribute(p.Page.Document.GetElementById(first), "style", step % 2 == 0 ? one : "");
            p.Flush();
            p.SetAttribute(p.Page.Document.GetElementById(second), "style", step % 2 == 0 ? other : "");
            p.Flush();
            p.Repaint(painter, retained, in options);
            Assert.True(painter.PatchedPaints > patched, $"step {step}: declined {painter.LastPatchDecline}");
            PatchAroundWholeBoxesTests.Equal(p, before.Current, retained, in options, $"step {step}");
        }
    }

    // A layout of a page with collapsed borders says which fragments it changed, those whose borders alone did included.
    [Theory]
    [InlineData("a", "background:#cfc", true)]
    [InlineData("t", "border-color:red", false)]
    [InlineData("t", "height:30px", false)]
    public void CollapsedBordersAreComparedByALayout(string id, string style, bool patches)
    {
        InteractivePage p = InteractivePage.Create(Markup, Options());
        var painter = new Painter();
        var retained = new RetainedDisplayList();
        var options = new PaintOptions(400, 300) { Scroll = p.Page.Scroll };
        p.Repaint(painter, retained, in options);
        for (int step = 0; step < 4; step++)
        {
            var before = new RetainedDisplayList();
            PatchAroundWholeBoxesTests.Full(p, before, in options);
            retained.ClearDamage();
            int patched = painter.PatchedPaints;
            p.SetAttribute(p.Page.Document.GetElementById(id), "style", step % 2 == 0 ? style : "");
            p.Repaint(painter, retained, in options);
            if (patches)
            {
                Assert.True(painter.PatchedPaints > patched, $"step {step}: declined {painter.LastPatchDecline}");
            }

            PatchAroundWholeBoxesTests.Equal(p, before.Current, retained, in options, $"step {step}");
        }
    }

    private static HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };
}
