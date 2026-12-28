using System.Collections.Generic;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml.Mutation;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>Which scroll markers a container gets, how they look by default, and when their state shows (CSS Overflow 5 section 3).</summary>
public class ScrollMarkerBoxTests
{
    private static HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200, Scrollbars = ScrollbarMode.Hidden };

    private static InteractivePage Open(string html) => InteractivePage.Create(html, Options());

    private static int Markers(InteractivePage p) =>
        Enumerable.Range(0, p.Page.Styled.Count).Count(i => !p.Page.Styled.IsFreeSlot(i) && p.Page.Styled.KindOf(i) == (byte)StyledNodeKind.ScrollMarker);

    [Fact]
    public void ABoxTheContainerDoesNotScrollHasNoMarkerInItsGroup()
    {
        InteractivePage p = Open("""
            <style>
              #s { scroll-marker-group: before; overflow: hidden; }
              #s::scroll-marker-group { display: flex; }
              .m::scroll-marker { content: "x"; }
            </style>
            <div id=s>
              <div class=m></div>
              <div style="position:absolute"><div class=m></div></div>
              <div style="contain:layout"><div class=m style="position:fixed"></div></div>
              <div style="position:relative"><div class=m style="position:absolute"></div><div class=m style="position:fixed"></div></div>
            </div>
            """);

        Assert.Equal(3, Markers(p));
    }

    [Fact]
    public void AMarkerLooksLikeALinkAndItsGroupTakesNoSizeFromIt()
    {
        InteractivePage p = Open("""
            <style>
              body { margin: 0 }
              #s { scroll-marker-group: before; overflow: hidden; height: 20px; }
              #s::scroll-marker-group { border-top: 2px solid; }
              div div::scroll-marker { content: "marker"; }
            </style>
            <div id=s><div>a</div></div>
            """);

        var st = p.Page.Styled;
        int marker = Enumerable.Range(0, st.Count).Single(i => !st.IsFreeSlot(i) && st.KindOf(i) == (byte)StyledNodeKind.ScrollMarker);
        var look = st.Styles[st.StyleOf(marker)];
        Assert.Equal((0f, 0f, 238 / 255f), (look.Color.R, look.Color.G, look.Color.B));
        Assert.NotEqual(TextDecorationLines.None, look.TextDecorationLine);

        // The group is size contained, so its automatic height holds its border only and the container starts right below it.
        Assert.Equal(2, p.Layout.GetBoundingClientRect(Ix.Id(p, "s")).Y, 0.01);
    }

    [Fact]
    public void AFlushMarksTheCurrentMarkerOfAPageThatWasNeverScrolled()
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("""
            <style>
              #s { scroll-marker-group: after; overflow: hidden; width: 100px; height: 100px; }
              div div { height: 100px; }
              div div::scroll-marker { content: "x"; }
            </style>
            <div id=s><div id=a></div><div></div></div>
            """), Options());

        p.Flush();

        Assert.Single(p.ScrollControlState.CurrentTargets);
    }

    [Fact]
    public void ALinkBecomesCurrentWhenItsGroupIsMadeByAScriptChange()
    {
        MutableDocument md = MutableDocument.Parse("""
            <style>.g { scroll-target-group: auto } #s { height: 100px; overflow: auto } #s div { height: 100px }</style>
            <div id=w><a href="#a">a</a> <a href="#b">b</a></div>
            <div id=s><div id=a></div><div id=b></div></div>
            """);
        InteractivePage p = InteractivePage.Create(md, Options());
        p.Flush();
        Assert.Empty(p.ScrollControlState.CurrentTargets);

        md.GetElementById("w").SetAttribute("class", "g");
        p.Flush();

        Assert.Single(p.ScrollControlState.CurrentTargets);
    }

    [Fact]
    public void TheMarkerUnderThePointerIsHoveredAndSoIsItsGroup()
    {
        InteractivePage p = Open("""
            <style>
              body { margin: 0 }
              #s { scroll-marker-group: before; overflow: hidden; width: 100px; height: 40px }
              #s::scroll-marker-group { display: block; height: 20px; position: absolute; top: 100px; width: 100px }
              #s::scroll-marker-group:hover { background: blue }
              #s div { height: 40px }
              #s div::scroll-marker { content: ""; display: inline-block; width: 20px; height: 20px; background: red }
              #s div::scroll-marker:hover { background: green }
            </style>
            <div id=s><div></div><div></div></div>
            """);

        p.HandlePointer(Ix.Move(5, 105));
        Assert.Equal((1, 1), Hovered(p));

        p.HandlePointer(Ix.Move(5, 10));
        Assert.Equal((0, 0), Hovered(p));
    }

    // How many markers are drawn green and how many groups blue.
    private static (int Markers, int Groups) Hovered(InteractivePage p)
    {
        var st = p.Page.Styled;
        int markers = 0, groups = 0;
        foreach ((int part, int _) in st.ScrollParts)
        {
            foreach (int node in Family(st, part))
            {
                var color = st.Styles[st.StyleOf(node)].BackgroundColor;
                markers += st.KindOf(node) == (byte)StyledNodeKind.ScrollMarker && color.G > 0.4f && color.R == 0 ? 1 : 0;
                groups += st.KindOf(node) == (byte)StyledNodeKind.ScrollMarkerGroup && color.B > 0.9f ? 1 : 0;
            }
        }

        return (markers, groups);
    }

    private static IEnumerable<int> Family(StyledTree st, int part)
    {
        yield return part;
        for (int child = st.FirstChildOf(part); child >= 0 && st.KindOf(part) == (byte)StyledNodeKind.ScrollMarkerGroup; child = st.NextSiblingOf(child))
        {
            if (!st.ScrollParts.Any(e => e.Key == child))
            {
                yield return child;
            }
        }
    }
}
