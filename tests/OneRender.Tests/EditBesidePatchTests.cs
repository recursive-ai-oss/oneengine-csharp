using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Typing into a field while the page changes around the typed text: a text area whose own box changes, and a list of results under
/// the field that gets other rows while the page is laid out more than once between paints. The list is brought up to date in place,
/// and every step is compared with a full paint, pixel for pixel.
/// </summary>
public class EditBesidePatchTests
{
    private const int W = 500, H = 400;

    private sealed class Surface
    {
        public readonly InteractivePage Page;
        public readonly MutableDocument Doc;
        public readonly Painter Painter = new();
        public readonly RetainedDisplayList List = new();
        public readonly PaintOptions Options;
        private double _time = 1000;

        public Surface(string body)
        {
            var fonts = FontProviders.CreateDefault();
            Doc = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:12px Liberation Sans}p{margin:0;height:14px}</style><body>" + body);
            Page = InteractivePage.Create(Doc, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
            Options = new PaintOptions(W, H) { Fonts = fonts, Scroll = Page.Page.Scroll, Images = new ImageStore(_ => null) };
            Page.Repaint(Painter, List, in Options);
        }

        public double Tick() => _time += 16;

        public void BlinkTo(double time) => _time = time;

        public MutableNode Node(string id) => Doc.Root.QuerySelector("#" + id);

        public void Focus(string id)
        {
            Page.Focus(Node(id), FocusReason.Script);
            Page.Advance(Tick());
            Page.Repaint(Painter, List, in Options);
        }

        public void Paint(string what)
        {
            Page.Advance(Tick());
            Page.Repaint(Painter, List, in Options);
            byte[] now = DisplayListRasterizer.Render(List.Current, W, H, new RasterOptions()).ToPng();
            var fresh = new DisplayList();
            Page.Page.Paint(fresh);
            Assert.True(DisplayListRasterizer.Render(fresh, W, H, new RasterOptions()).ToPng().SequenceEqual(now), what + ": differs from a full paint");
        }
    }

    private static readonly string Filler = string.Concat(Enumerable.Repeat("<p>filler", 60));

    [Fact]
    public void ATextareaWhoseOwnBoxChangesIsPatched()
    {
        var s = new Surface("<textarea id=f style='width:200px;height:40px'>one</textarea>" + Filler);
        s.Focus("f");
        for (int step = 0; step < 6; step++)
        {
            int patched = s.Painter.PatchedPaints;
            s.Page.InsertText("x", s.Tick());
            s.Node("f").SetAttribute("style", "width:200px;height:40px;color:" + (step % 2 == 0 ? "#900" : "#009"));
            s.Paint($"step {step}");
            Assert.True(s.Painter.PatchedPaints > patched, $"step {step}: declined {s.Painter.LastPatchDecline} at {s.Painter.LastReclassifyFragment}");
        }
    }

    // The first layout gives the edited block another number of lines, the second types one more character into its last line.
    [Fact]
    public void ABlockThatGainsALineBeforeAnotherLayoutIsPaintedWithoutThePage()
    {
        var s = new Surface("<div id=f contenteditable style='width:150px'>start</div><p id=a>after" + Filler);
        s.Focus("f");
        s.Page.CollapseSelection(s.Node("f").FirstChild, 5);
        s.Paint("caret");
        int reshaped = s.Painter.ReshapedPaints;
        for (int step = 0; step < 6; step++)
        {
            s.Page.InsertText(" more words here", s.Tick());
            s.Page.Flush();
            s.Page.InsertText("x", s.Tick());
            s.Page.Flush();
            s.Paint($"step {step}");
        }

        Assert.True(s.Painter.ReshapedPaints > reshaped, $"declined {s.Painter.LastPatchDecline} / unit {s.Painter.LastUnitDecline}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResultsUnderAFieldArePaintedWithoutThePage(bool typing)
    {
        var s = new Surface("<input id=f value=q style='width:160px'><p style='background:#eee'>results<div id=r style='background:#ffd'><p>first<p>second</div><p id=a>after" + Filler);
        s.Focus("f");
        for (int step = 0; step < 6; step++)
        {
            int followed = s.Painter.ReshapedPaints + s.Painter.PatchedPaints;
            if (typing)
            {
                s.Page.InsertText("a", s.Tick());
            }

            s.Node("r").SetInnerHtml(string.Concat(Enumerable.Range(0, 2 + (step % 3)).Select(i => $"<p>result {step}.{i}")));
            s.Page.Flush();
            s.Node("a").SetAttribute("style", step % 2 == 0 ? "color:red" : "color:blue");
            s.Page.Flush();
            s.Paint($"step {step}");
            Assert.True(s.Painter.ReshapedPaints + s.Painter.PatchedPaints > followed, $"step {step}: declined {s.Painter.LastPatchDecline} / unit {s.Painter.LastUnitDecline}");
        }

        // The record of the caret followed the items: blinks rewrite the right ones.
        for (int blink = 0; blink < 2; blink++)
        {
            s.BlinkTo(s.Page.NextCaretBlinkTime(s.Tick()));
            s.Paint($"blink {blink}");
        }

        // The field goes on being patched afterwards.
        int patched = s.Painter.PatchedPaints;
        s.Page.InsertText("b", s.Tick());
        s.Paint("typing afterwards");
        Assert.True(s.Painter.PatchedPaints > patched, $"typing afterwards: declined {s.Painter.LastPatchDecline}");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" placeholder=Search")]
    public void AChangeBesideAFocusedEmptyFieldIsPatched(string placeholder)
    {
        var s = new Surface("<input id=f style='width:160px'" + placeholder + "><p id=a>after<p id=b>next" + Filler);
        s.Focus("f");
        for (int step = 0; step < 6; step++)
        {
            int patched = s.Painter.PatchedPaints;
            s.Node("a").SetAttribute("style", step % 2 == 0 ? "color:red" : "color:blue");
            s.Paint($"step {step}");
            Assert.True(s.Painter.PatchedPaints > patched, $"step {step}: declined {s.Painter.LastPatchDecline}");
            s.BlinkTo(s.Page.NextCaretBlinkTime(s.Tick()));
            s.Paint($"blink {step}");
        }

        // What changes the field itself, or what it holds, still shows.
        s.Node("f").SetAttribute("style", "width:200px;color:green");
        s.Paint("field restyled");
        s.Node("b").SetAttribute("style", "color:red");
        s.Paint("beside it again");
        s.Page.InsertText("q", s.Tick());
        s.Paint("typed");
        s.Node("b").SetAttribute("style", "color:blue");
        s.Paint("beside the text");
    }
}
