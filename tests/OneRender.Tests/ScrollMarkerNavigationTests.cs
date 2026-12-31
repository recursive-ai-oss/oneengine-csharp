using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where the focus, the group's scroll position and the states of scroll markers go (CSS Overflow 5 section 3).</summary>
public class ScrollMarkerNavigationTests
{
    private static (MutableDocument Doc, InteractivePage Page) Open(string html)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}</style>" + html);
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = Layout.ScrollbarMode.Hidden });
        p.Flush();
        return (md, p);
    }

    private static void Click(InteractivePage p, double x, double y)
    {
        p.HandlePointer(Ix.Move(x, y));
        p.HandlePointer(Ix.Down(x, y));
        p.HandlePointer(Ix.Up(x, y));
        p.Flush();
    }

    private static string Tab(InteractivePage p, bool back = false)
    {
        p.HandleKey(Ix.Key("Tab", m: back ? KeyModifiers.Shift : KeyModifiers.None));
        p.Flush();
        return Ix.IdOf(p.FocusedElement);
    }

    private const string Links = "<style>#s{height:100px;overflow:auto;scroll-marker-group:before}#s::scroll-marker-group{height:10px;display:flex}"
        + "section{height:80px}section::scroll-marker{content:'';width:50px;height:10px;background:red}section::scroll-marker:focus{background:#008000}</style>"
        + "<div id=s><section id=a tabindex=0></section><section id=b tabindex=-1><button id=in></button></section><section id=c tabindex=0></section></div>";

    [Fact]
    public void APressedLinkMarkerHasTheFocusAndTabGoesOnFromItsElement()
    {
        (MutableDocument md, InteractivePage p) = Open(Links);
        Click(p, 5, 5);
        Assert.Equal("s", Ix.IdOf(p.FocusedElement));
        Assert.True(p.ScrollPartFocused);
        Assert.Equal("a", Tab(p));
        Click(p, 55, 5);
        Assert.Equal("in", Tab(p));
    }

    [Fact]
    public void ShiftTabFromAPressedLinkMarkerGoesBeforeItsElement()
    {
        (MutableDocument md, InteractivePage p) = Open(Links);
        Click(p, 105, 5);
        Assert.Equal("in", Tab(p, back: true));
    }

    [Theory]
    [InlineData("height:100px", 0, "a")]
    [InlineData("height:100px", 1, "b")]
    [InlineData("height:100px", 2, "c")]
    [InlineData("column-wrap:wrap;column-height:100px;height:150px", 2, "c")]
    public void TabFromAPressedColumnMarkerStartsAtTheColumn(string size, int marker, string expected)
    {
        int columns = size.Contains("wrap") ? 2 : 3;
        (MutableDocument md, InteractivePage p) = Open($"<style>#m{{columns:{columns};column-fill:auto;overflow:hidden;scroll-marker-group:before;{size}}}#m::scroll-marker-group{{height:20px;display:flex}}"
            + "#m::column::scroll-marker{content:'';width:20px;height:20px;margin-right:5px}#m div{height:100px}</style>"
            + "<div id=m><div id=a tabindex=0></div><div id=b tabindex=0></div><div id=c tabindex=0></div></div>");
        Click(p, 5 + (marker * 25), 5);
        Assert.Equal(expected, Tab(p));
    }

    [Theory]
    [InlineData("", 600)]
    [InlineData("scroll-snap-type:x mandatory", 450)]
    public void TheGroupScrollsToShowTheCurrentMarker(string snap, double expected)
    {
        var boxes = new System.Text.StringBuilder();
        for (int i = 0; i < 8; i++)
        {
            boxes.Append("<div></div>");
        }

        (MutableDocument md, InteractivePage p) = Open("<style>#s{width:400px;height:100px;overflow:auto;white-space:nowrap;scroll-marker-group:after}"
            + "#s::scroll-marker-group{display:flex;width:200px;height:20px;overflow:auto;" + snap + "}"
            + "#s div{display:inline-block;width:400px;height:50px}#s div::scroll-marker{content:'';flex:none;width:100px;height:20px;background:red;"
            + (snap.Length > 0 ? "scroll-snap-align:center" : "") + "}#s div::scroll-marker:target-current{background:#008000}</style><div id=s>" + boxes + "</div>");
        Node s = Ix.Id(p, "s");
        var ends = new List<string>();
        p.DeferScrollEvents = true;
        p.Events.AddEventListener(s, "scrollend", _ => ends.Add("end"));
        // To the sixth box, or to the last one.
        p.ScrollElementTo(s, snap.Length > 0 ? 2000 : 10000, 0);
        p.Flush();
        p.DispatchPendingScrollEvents();
        Assert.Single(ends);
        p.DispatchPendingScrollEvents();
        Assert.Equal(2, ends.Count);

        // The group shows the marker: its own scroll position puts the sixth marker in the middle, or the last one at the end.
        Assert.Equal((0, 128, 0), PixelAt(p, snap.Length > 0 ? 100 : 195, 110));
        Assert.Equal(expected, GroupOffset(p));
    }

    private static (int, int, int) PixelAt(InteractivePage p, int x, int y)
    {
        var list = new OneRender.Painting.RetainedDisplayList();
        p.Repaint(new OneRender.Painting.Painter(), list, new OneRender.Painting.PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault(), Scroll = p.Page.Scroll });
        RgbaImage image = DisplayListRasterizer.Render(list.Current, 400, 300, new RasterOptions());
        int at = ((y * 400) + x) * 4;
        return (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
    }

    private static double GroupOffset(InteractivePage p)
    {
        var st = p.Page.Styled;
        foreach ((int part, int _) in st.ScrollParts)
        {
            if (st.KindOf(part) == (byte)Tree.StyledNodeKind.ScrollMarkerGroup)
            {
                var f = p.Page.Fragments.FragmentOf(p.Page.Boxes.PrincipalBox(st.Make(part)));
                return p.Page.Scroll.GetOffset(p.Page.Fragments, p.Page.Boxes.Make(f.Box.Index)).X;
            }
        }

        return -1;
    }

    [Fact]
    public void AWheelScrollThatSnapsBackStillEnds()
    {
        (MutableDocument md, InteractivePage p) = Open("<style>#s{width:200px;height:100px;overflow:auto;white-space:nowrap;scroll-snap-type:x mandatory}"
            + "#s div{display:inline-block;width:200px;height:50px;scroll-snap-align:start}</style><div id=s><div></div><div></div></div>");
        int ends = 0;
        p.Events.AddEventListener(Ix.Id(p, "s"), "scrollend", _ => ends++);
        p.HandleWheel(new WheelInput { X = 50, Y = 50, DeltaX = 20 });
        p.DispatchPendingScrollEvents();
        Assert.Equal(0, p.Layout.ScrollLeft(Ix.Id(p, "s")));
        Assert.Equal(1, ends);
    }

    [Fact]
    public void AMarkerWithoutAGroupHasNoStyleToRead()
    {
        (MutableDocument md, InteractivePage p) = Open("<style>#s{width:100px;height:50px;overflow:auto;scroll-marker-group:before}div div{height:100px}"
            + "#s div::scroll-marker{content:'';width:20px;height:20px;background:#008000}#s div::scroll-marker:target-current{background:#00f}</style><div id=s><div></div><div id=item></div></div>");
        MutableNode s = md.GetElementById("s"), item = md.GetElementById("item");
        string? Background()
        {
            var styles = p.FlushStyles();
            return styles.GetPseudoStyleToRead(md.Snapshot().ToNode(item), RecursiveAI.OneHtml.Css.PseudoElementKind.ScrollMarker)?.GetComputedValue("background-color");
        }

        p.ScrollElementTo(Ix.Id(p, "s"), 0, 100);
        Assert.Equal("rgb(0, 0, 255)", Background());
        s.SetAttribute("style", "scroll-marker-group:none");
        p.Flush();
        p.ScrollElementTo(Ix.Id(p, "s"), 0, 0);
        Assert.Null(Background());
        s.SetAttribute("style", "scroll-marker-group:before");
        p.Flush();
        Assert.Equal("rgb(0, 128, 0)", Background());
    }
}
