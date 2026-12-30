using OneRender.Interaction;
using OneRender.Image;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public sealed class GeometryApiTests
{
    [Fact]
    public void ScrollLeftOfATextFieldMovesItsText()
    {
        InteractivePage p = Ix.Page("<style>#i{width:100px;height:50px}</style><input id=i value='qwertyuiopasddfghjklzxcvbnmqwertyuiopasddfghjklzxcvbnmqwer'>", 400, 200);
        Node i = Ix.Id(p, "i");
        Assert.Equal(0, p.Layout.ScrollLeft(i));
        Assert.True(p.ScrollTo(i, new ScrollToOptions { Left = 10 }));
        Assert.Equal(10, p.Layout.ScrollLeft(i));
        Assert.True(p.ScrollTo(i, new ScrollToOptions { Left = 0 }));
        Assert.Equal(0, p.Layout.ScrollLeft(i));
        Assert.True(p.ScrollBy(i, new ScrollToOptions { Left = 10 }));
        Assert.Equal(10, p.Layout.ScrollLeft(i));
    }

    [Fact]
    public void ARangeHasTheBoxesInsideDisplayContentsElements()
    {
        InteractivePage p = Ix.Page(
            "<style>body{margin:0}#c div{line-height:20px}.h{height:30px}</style><div id=c><div id=a>before</div><div style=display:contents><div class=h>x</div><div style=display:contents><div style=display:contents><div class=h>y</div></div></div></div><div id=b>after</div></div>", 400, 300);
        Node c = Ix.Id(p, "c");
        Rect r = p.Layout.GetRangeBoundingClientRect(c, 1, c, 2);
        Assert.Equal((20, 60), (r.Y, r.Height));
    }

    [Fact]
    public void ACaretPositionOverAnSvgShapeIsInTheShape()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0><svg width=100 height=100><circle id=o cx=50 cy=50 r=50 /></svg><p>text</p>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.True(p.MutableCaretPositionFromPoint(50, 50, out MutableNode node, out int offset));
        Assert.Equal(("circle", 0), (node.LocalName, offset));
    }

    [Fact]
    public void ATextControlInAShadowTreeGivesItsOwnCaretPosition()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0><div><template shadowrootmode=open><input value=text></template></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.True(p.MutableTextControlCaretFromPoint(2, 10, out MutableNode control, out int offset));
        Assert.Equal(("input", 0), (control.LocalName, offset));
    }

    [Fact]
    public void FirstLetterTextHasRangeRects()
    {
        InteractivePage p = Ix.Page("<style>body{margin:0}div::first-letter{background:red}</style><div id=t>A</div><div id=u>Bcd ef</div>", 400, 300);
        Node t = Ix.Id(p, "t").FirstChild, u = Ix.Id(p, "u").FirstChild;
        Assert.True(p.Layout.GetRangeBoundingClientRect(t, 0, t, 1).Width > 0);
        Rect whole = p.Layout.GetRangeBoundingClientRect(u, 0, u, 6), first = p.Layout.GetRangeBoundingClientRect(u, 0, u, 1), rest = p.Layout.GetRangeBoundingClientRect(u, 1, u, 6);
        Assert.True(first.Width > 0);
        Assert.Equal(whole.X, first.X);
        Assert.Equal(first.Right, rest.X, 0.5);
        Assert.Equal(whole.Right, rest.Right, 0.5);
        Rect caret = p.Layout.GetRangeBoundingClientRect(u, 0, u, 0);
        Assert.True(caret.Height > 0 && caret.X == first.X);
        Assert.True(p.CaretPositionFromPoint(rest.Right - 1, rest.Y + rest.Height / 2, out Node at, out int offset));
        Assert.Equal((u, 6), (at, offset));
    }
}
