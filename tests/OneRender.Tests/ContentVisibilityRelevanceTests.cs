using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Containment 2 section 4.3: an interactive page skips the contents of the auto elements that are not relevant to the user.</summary>
public class ContentVisibilityRelevanceTests
{
    private const string Body =
        "<div id=top tabindex=0 style='height:20px'></div><div style='height:3000px'></div>" +
        "<div id=a style='content-visibility:auto;contain-intrinsic-height:auto 100px'><div id=kid tabindex=0 style='height:40px;background:red'>text</div></div>" +
        "<div id=b style='content-visibility:auto;contain-intrinsic-height:100px'><div style='height:40px'></div></div>" +
        "<div style='height:3000px'></div>";

    private static double Height(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id)).Height;

    private static void Frame(InteractivePage p, ref double time) => p.Advance(time += 16);

    [Fact]
    public void ScrollingMakesAnElementRelevantAndItsSizeIsRemembered()
    {
        InteractivePage p = Ix.Page(Body);
        var told = new List<string>();
        foreach (string id in new[] { "a", "b" })
        {
            p.Events.AddEventListener(Ix.Id(p, id), "contentvisibilityautostatechange", e => told.Add(id + ":" + ((ContentVisibilityAutoStateChangeEvent)e).Skipped));
        }

        Assert.Equal(100, Height(p, "a"));
        double time = 0;
        Frame(p, ref time);
        Assert.Equal(["a:True", "b:True"], told);
        Assert.False(p.Layout.CheckVisibility(Ix.Id(p, "kid"), new CheckVisibilityOptions { ContentVisibilityAuto = true }));

        told.Clear();
        p.ScrollViewport(new ScrollToOptions { Top = 2900 });
        Frame(p, ref time);
        Assert.Equal(40, Height(p, "a"));
        Assert.Equal(40, Height(p, "b"));
        Assert.Equal(["a:False", "b:False"], told);
        AssertSameAsScrolledThere(p, 2900);

        p.ScrollViewport(new ScrollToOptions { Top = 0 });
        Frame(p, ref time);
        // What content-visibility: auto rendered is remembered (CSS Sizing 4 §5.2.1).
        Assert.Equal(40, Height(p, "a"));
        Assert.Equal(40, Height(p, "b"));
        Assert.False(p.Layout.CheckVisibility(Ix.Id(p, "kid"), new CheckVisibilityOptions { ContentVisibilityAuto = true }));
    }

    [Fact]
    public void TheContentsOfAHiddenBoxAreSkippedButNotTheBox()
    {
        var md = MutableDocument.Parse(Ix.Head + "<div id=c style='content-visibility:hidden'><div id=a></div></div><svg><circle id=s r=5></circle></svg></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        MutableNode c = md.GetElementById("c"), a = md.GetElementById("a");
        Assert.True(p.Layout.IsContentSkipped(a));
        Assert.False(p.Layout.IsContentSkipped(c));
        Assert.False(p.Layout.IsContentSkipped(md.GetElementById("s")));
        c.SetAttribute("style", "");
        Assert.False(p.Layout.IsContentSkipped(a));
    }

    [Fact]
    public void FocusAndSelectionMakeAnElementRelevant()
    {
        InteractivePage p = Ix.Page(Body);
        double time = 0;
        Assert.Equal(100, Height(p, "b"));
        p.SelectAllChildren(Ix.Id(p, "b"));
        Assert.Equal(40, Height(p, "b"));
        Assert.Equal(100, Height(p, "a"));
        Assert.True(p.Layout.CheckVisibility(Ix.Id(p, "b").FirstChild, new CheckVisibilityOptions { ContentVisibilityAuto = true }));
        p.SelectAllChildren(Ix.Id(p, "top"));
        Assert.False(p.Layout.CheckVisibility(Ix.Id(p, "b").FirstChild, new CheckVisibilityOptions { ContentVisibilityAuto = true }));

        p.Focus(Ix.Id(p, "kid"), preventScroll: true, focusVisible: null);
        Assert.Equal(40, Height(p, "a"));
        p.Focus(Ix.Id(p, "top"), preventScroll: true, focusVisible: null);
        Frame(p, ref time);
        Assert.Equal(40, Height(p, "a")); // the remembered height
        Assert.False(p.Layout.CheckVisibility(Ix.Id(p, "kid"), new CheckVisibilityOptions { ContentVisibilityAuto = true }));
    }

    [Fact]
    public void ScrollIntoViewReachesSkippedContentsAndNotHiddenOnes()
    {
        InteractivePage p = Ix.Page(Body + "<div style='content-visibility:hidden'><div id=in></div></div>");
        Assert.False(p.ScrollIntoView(Ix.Id(p, "in")));
        Assert.True(p.ScrollIntoView(Ix.Id(p, "kid")));
        double time = 0;
        Frame(p, ref time);
        Assert.Equal(40, Height(p, "a"));
    }

    [Theory]
    [InlineData("hidden", 0)]
    [InlineData("visible", 200)]
    public void AHiddenElementHasNoAnchorForBoxesOutsideIt(string visibility, double left)
    {
        InteractivePage p = Ix.Page("<div style='position:relative'><div style='width:400px;content-visibility:" + visibility + "'><div style='anchor-name:--a;width:200px;height:20px'></div></div>"
            + "<div id=b style='position:absolute;position-anchor:--a;left:anchor(right);width:10px;height:10px'></div></div>");
        Assert.Equal(left, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).X);
    }

    [Fact]
    public void AnAnchorInUseKeepsItsElementFromSkipping()
    {
        InteractivePage p = Ix.Page("<div style='position:relative'><div id=lock style='content-visibility:auto;contain-intrinsic-height:100px'><div style='anchor-name:--a;height:20px'></div></div>"
            + "<div style='position:absolute;top:anchor(--a bottom);width:10px;height:10px'></div></div><div style='height:5000px'></div>");
        double time = 0;
        Frame(p, ref time);
        p.ScrollViewport(new ScrollToOptions { Top = 4000 });
        Frame(p, ref time);
        Frame(p, ref time);
        Assert.Equal(20, Height(p, "lock"));
    }

    [Fact]
    public void AReferenceMadeWhileAnElementSkipsDoesNotWakeIt()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0'><div style='position:relative'>"
            + "<div id=lock style='content-visibility:auto'><div id=in style='anchor-name:--a;width:200px;height:20px'></div></div>"
            + "<div id=b></div></div><div style='height:5000px'></div>");
        InteractivePage p = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        double time = 0;
        Frame(p, ref time);
        p.ScrollViewport(new ScrollToOptions { Top = 4000 });
        Frame(p, ref time);
        Frame(p, ref time);
        Assert.True(p.Layout.IsContentSkipped(md.GetElementById("in")));
        md.GetElementById("b").SetAttribute("style", "position:absolute;left:anchor(--a right,0px);width:10px;height:10px");
        Assert.True(p.Layout.IsContentSkipped(md.GetElementById("in")));
    }

    [Fact]
    public void AFrameWithNothingMovedAllocatesNothing()
    {
        InteractivePage p = Ix.Page(Body);
        double time = 0;
        Frame(p, ref time);
        Frame(p, ref time);
        Allocation.AssertZero(() => p.Advance(time += 16), "a frame over skipped elements");
    }

    [Fact]
    public void HiddenReplacedContentIsNotDrawn()
    {
        InteractivePage p = Ix.Page("<svg width=20 height=20 style='content-visibility:hidden'><rect width=20 height=20></rect></svg>");
        var list = new RetainedDisplayList();
        new Painter().Paint(p.Page.Fragments, list, new PaintOptions(400, 300));
        for (int i = 0; i < list.Current.Count; i++)
        {
            Assert.NotEqual(ItemKind.SvgImage, list.Current[i].Kind);
        }
    }

    // A page taken there by one scroll from the start lays out and paints like one that has been to and fro.
    private static void AssertSameAsScrolledThere(InteractivePage p, double top)
    {
        InteractivePage q = Ix.Page(Body);
        q.ScrollViewport(new ScrollToOptions { Top = top });
        q.Advance(16);
        var a = new RetainedDisplayList();
        var b = new RetainedDisplayList();
        new Painter().Paint(p.Page.Fragments, a, new PaintOptions(400, 300) { Scroll = p.Page.Scroll });
        new Painter().Paint(q.Page.Fragments, b, new PaintOptions(400, 300) { Scroll = q.Page.Scroll });
        Assert.Equal(b.Current.Count, a.Current.Count);
        for (int k = 0; k < a.Current.Count; k++)
        {
            Assert.Equal(b.Current[k].Kind, a.Current[k].Kind);
            Assert.Equal(b.Current[k].RootBounds, a.Current[k].RootBounds);
        }
    }
}

/// <summary>CSS Containment 2 sections 3 and 4: what content-visibility turns on.</summary>
public class ContentVisibilityContainmentTests
{
    [Fact]
    public void ASkippedReplacedElementHasNoNaturalSize()
    {
        InteractivePage p = Ix.Page("<canvas id=c width=60 height=60 style='content-visibility:hidden'></canvas>");
        Assert.Equal(0, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("hidden")]
    public void TheBoxGivesNoBaseline(string value)
    {
        InteractivePage p = Ix.Page("<div style='display:flex;align-items:baseline'><div id=a style='height:40px;width:20px'>x</div><div id=b style='content-visibility:" + value + ";height:40px;width:20px;padding-top:10px'>x</div></div>");
        // With b's text giving a baseline, a would sit exactly b's padding lower than b.
        Assert.NotEqual(p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Y + 10, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y, 3);
    }
}

/// <summary>CSS Containment 2 section 4: the contents of a hidden element stay hidden through a restyle of it.</summary>
public class ContentVisibilityRestyleTests
{
    [Fact]
    public void TextOfAMovedHiddenElementStaysHidden()
    {
        var md = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!DOCTYPE html><body><div id=t style='position:absolute;content-visibility:hidden'>FAIL</div>");
        InteractivePage p = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        StructuralEditEqualityTests.Find(md, "t").SetAttribute("style", "position:absolute;content-visibility:hidden;left:100px");
        p.Flush();
        StructuralEditEqualityTests.AssertSameAsFresh(p, md, "moved", StructuralEditEqualityTests.Options());
    }
}

/// <summary>CSS Containment 2 section 4.4: an element inserted out of sight is told once, as skipping.</summary>
public class ContentVisibilityInsertionTests
{
    [Theory]
    [InlineData("top", false)]
    [InlineData("bottom", true)]
    public void TheFirstStateOfAnInsertedElementIsItsOwn(string where, bool skipped)
    {
        var md = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!DOCTYPE html><body><div id=top></div><div style='height:10000px'></div><div id=bottom></div>");
        InteractivePage p = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        p.Advance(16);
        var made = md.CreateElement("div");
        made.SetAttribute("style", "content-visibility:auto");
        var told = new List<bool>();
        StructuralEditEqualityTests.Find(md, where).AppendChild(made);
        p.Events.AddEventListener(p.Page.Document.DocumentElement, "contentvisibilityautostatechange", e => told.Add(((ContentVisibilityAutoStateChangeEvent)e).Skipped), new EventListenerOptions { Capture = true });
        p.Advance(32);
        p.Advance(48);
        Assert.Equal([skipped], told);

        told.Clear();
        var second = md.CreateElement("div");
        second.SetAttribute("style", "content-visibility:auto");
        StructuralEditEqualityTests.Find(md, "bottom").AppendChild(second);
        p.Advance(64);
        p.Advance(80);
        Assert.Equal([true], told);
    }
}

/// <summary>CSS Containment 2 section 4: hiding a scroller's contents keeps where it was scrolled to.</summary>
public class ContentVisibilityScrollTests
{
    [Fact]
    public void AHiddenScrollerKeepsItsPosition()
    {
        var md = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!DOCTYPE html><body><div id=t style='height:100px;overflow-y:scroll'><div style='height:3000px'></div></div>");
        InteractivePage p = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        var t = StructuralEditEqualityTests.Find(md, "t");
        p.ScrollTo(t, new ScrollToOptions { Top = 2000 });
        p.Advance(16);
        t.SetAttribute("style", "height:100px;overflow-y:scroll;content-visibility:hidden");
        p.Advance(32);
        t.SetAttribute("style", "height:100px;overflow-y:scroll");
        p.Advance(48);
        Assert.Equal(2000, p.Layout.ScrollTop(p.NodeOf(t)));
    }

    // CSS Containment 2 section 4.3: a query after the selection changed is answered for the selection as it is now, without a frame between.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AQueryAfterTheSelectionLeavesAnElementFindsItSkippedAgain(bool mutable)
    {
        var md = MutableDocument.Parse(Ix.Head + "<div style='height:3000px'></div>"
            + "<div id=c style='content-visibility:auto;contain-intrinsic-size:10px 20px'><div id=kid style='height:10px'>x</div></div></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        MutableNode c = md.GetElementById("c"), kid = md.GetElementById("kid");
        double CurrentHeight() => mutable ? p.Layout.GetBoundingClientRect(c).Height : p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Height;
        Assert.Equal(20, CurrentHeight());
        for (int turn = 0; turn < 2; turn++)
        {
            if (mutable)
            {
                p.SetBaseAndExtent(kid, 0, kid, 1);
            }
            else
            {
                p.SelectAllChildren(Ix.Id(p, "kid"));
            }

            Assert.Equal(10, CurrentHeight());
            p.RemoveSelection();
            Assert.Equal(20, CurrentHeight());
        }
    }

    // CSS Containment 2 section 4.3: an svg element is replaced, so content-visibility applies to it although it is display: inline.
    [Fact]
    public void AnInlineSvgIsToldThatItStartedSkipping()
    {
        InteractivePage p = Ix.Page("<svg id=near style='content-visibility:auto'></svg><div style='height:3000px'></div><svg id=s style='content-visibility:auto'></svg><span id=i style='content-visibility:auto'>x</span>");
        var told = new List<string>();
        foreach (string id in new[] { "near", "s", "i" })
        {
            p.Events.AddEventListener(Ix.Id(p, id), "contentvisibilityautostatechange", e => told.Add(id + ":" + ((ContentVisibilityAutoStateChangeEvent)e).Skipped));
        }

        p.Advance(16);
        Assert.Equal(["near:False", "s:True"], told);
        told.Clear();
        p.ScrollViewport(new ScrollToOptions { Top = 3000 });
        p.Advance(32);
        Assert.Equal(["near:True", "s:False"], told);
    }
}
