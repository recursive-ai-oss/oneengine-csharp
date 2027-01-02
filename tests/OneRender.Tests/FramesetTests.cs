using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// HTML rendering 15.6 (frames and framesets). The expected rectangles are what Chrome 156 gives in an 800 by 600 viewport.
public class FramesetTests
{
    private static InteractivePage Load(string markup) =>
        InteractivePage.Create("<!DOCTYPE html>" + markup, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

    private static string Frames(InteractivePage p)
    {
        var found = new List<string>();
        var stack = new Stack<Node>();
        stack.Push(p.Page.Document.DocumentElement);
        while (stack.Count > 0)
        {
            Node e = stack.Pop();
            if (e.LocalName == "frame")
            {
                var r = p.Layout.GetBoundingClientRect(e);
                found.Add(FormattableString.Invariant($"{r.X},{r.Y},{r.Width},{r.Height}"));
            }

            var kids = new List<Node>();
            foreach (Node c in e.Children)
            {
                if (c.IsElement)
                {
                    kids.Add(c);
                }
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return string.Join(" ", found);
    }

    [Theory]
    [InlineData("cols='4294967227*,*' frameborder=0", 2, "0,0,799,600 799,0,1,600")]
    [InlineData("cols='4294967227%,*' frameborder=0", 2, "0,0,800,600 800,0,0,600")]
    [InlineData("cols='100,100' frameborder=0", 2, "0,0,400,600 400,0,400,600")]
    [InlineData("cols='1000,1000' frameborder=0", 2, "0,0,400,600 400,0,400,600")]
    [InlineData("cols='10%,20%' frameborder=0", 2, "0,0,266,600 266,0,534,600")]
    [InlineData("cols='200,50%' frameborder=0", 2, "0,0,200,600 200,0,600,600")]
    [InlineData("cols='300,*,20%' frameborder=0", 3, "0,0,300,600 300,0,340,600 640,0,160,600")]
    [InlineData("cols='100,*'", 2, "0,0,100,600 106,0,694,600")]
    [InlineData("cols='*,*,*'", 3, "0,0,262,600 268,0,262,600 536,0,264,600")]
    [InlineData("cols='1*,2*' border=10", 2, "0,0,263,600 273,0,527,600")]
    [InlineData("rows='*,*' cols='*,*'", 4, "0,0,397,297 403,0,397,297 0,303,397,297 403,303,397,297")]
    [InlineData("", 2, "0,0,800,600 0,0,0,0")]
    public void FramesTakeTheRectanglesOfTheLists(string attributes, int frames, string expected) =>
        Assert.Equal(expected, Frames(Load($"<frameset {attributes}>{string.Concat(System.Linq.Enumerable.Repeat("<frame>", frames))}</frameset>")));

    [Fact]
    public void ANestedFramesetCutsItsRectangleAndFollowsAResize()
    {
        InteractivePage p = Load("<frameset cols='25%,*' frameborder=0><frame><frameset rows='*,*'><frame><frame></frameset></frameset>");
        Assert.Equal("0,0,200,600 200,0,600,300 200,300,600,300", Frames(p));
        p.Resize(400, 200);
        Assert.Equal("0,0,100,200 100,0,300,100 100,100,300,100", Frames(p));
    }

    [Fact]
    public void AnInsertedFrameAndChangedListsMoveTheRectanglesAsInAFreshPage()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><frameset cols='100,*' frameborder=0><frame><frame></frameset>");
        InteractivePage p = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        MutableNode frameset = document.DocumentElement.LastChild;
        frameset.InsertBefore(document.CreateElement("frame"), frameset.FirstChild);
        p.Flush();
        Assert.Equal("0,0,100,600 100,0,700,600 0,0,0,0", Frames(p));
        frameset.SetAttribute("cols", "100,200,*");
        p.Flush();
        Assert.Equal("0,0,100,600 100,0,200,600 300,0,500,600", Frames(p));
    }

    [Fact]
    public void AFramesetWithoutFramesPaintsNothing()
    {
        var image = HtmlRender.ToImage("<!DOCTYPE html><frameset style='overflow:scroll'></frameset>", new HtmlRenderOptions { Width = 40, Height = 40 });
        Assert.Equal(HtmlRender.ToImage("<!DOCTYPE html>", new HtmlRenderOptions { Width = 40, Height = 40 }).Pixels, image.Pixels);
    }

    [Fact]
    public void HugeListsAndManyChildrenStayBounded()
    {
        string cols = string.Concat(System.Linq.Enumerable.Repeat("1*,", 200000));
        InteractivePage p = Load($"<frameset cols='{cols}' rows='{cols}'>{string.Concat(System.Linq.Enumerable.Repeat("<frame>", 5000))}</frameset>");
        Assert.True(p.Page.Fragments.Count < 20000);
    }
}
