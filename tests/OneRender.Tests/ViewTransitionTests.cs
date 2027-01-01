using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Layout;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Same-document view transitions (CSS View Transitions 1 and 2), driven the way a script runtime drives them.</summary>
public class ViewTransitionTests
{
    private const string Html =
        "<!DOCTYPE html><html><head><style>html,body{margin:0;background:white}"
        + "#box{view-transition-name:box;view-transition-class:card;width:40px;height:40px;background:rgb(255,0,0)}"
        + ".moved#box{margin-left:100px;background:rgb(0,128,0)}STYLE</style></head><body><div id=box></div></body></html>";

    private const string Paused = "::view-transition-group(*),::view-transition-image-pair(*),::view-transition-old(*),::view-transition-new(*){animation-play-state:paused}";

    private sealed class Page
    {
        public readonly MutableDocument Document;
        public readonly InteractivePage Live;
        private readonly Painter _painter = new();
        private readonly RetainedDisplayList _list = new();

        public Page(string css = "", ScrollbarMode scrollbars = ScrollbarMode.Hidden)
        {
            Document = MutableDocument.Parse(Html.Replace("STYLE", css, StringComparison.Ordinal));
            Live = InteractivePage.Create(Document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100, Scrollbars = scrollbars });
        }

        public MutableNode Box => Find(Document.Root, "box");

        public void Move() => Box.SetAttribute("class", "moved");

        // One rendering update; returns the events it and what came before it raised.
        public List<(ViewTransitionEventKind, ViewTransitionError)> Frame(double ms)
        {
            Live.Advance(ms);
            Live.RunViewTransitionSteps();
            return Events();
        }

        public List<(ViewTransitionEventKind, ViewTransitionError)> Events()
        {
            var events = new List<(ViewTransitionEventKind, ViewTransitionError)>();
            while (Live.TryDequeueViewTransitionEvent(out ViewTransitionEvent e))
            {
                events.Add((e.Kind, e.Error));
            }

            return events;
        }

        public (int R, int G, int B) Pixel(int x, int y)
        {
            var options = new PaintOptions(200, 100) { Scroll = Live.Page.Scroll };
            Live.Repaint(_painter, _list, in options);
            RgbaImage image = DisplayListRasterizer.Render(_list.Current, 200, 100, new RasterOptions());
            int at = ((y * image.Width) + x) * 4;
            return (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
        }

        private static MutableNode Find(MutableNode node, string id)
        {
            for (MutableNode c = node.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element && c.GetAttribute("id") == id)
                {
                    return c;
                }

                MutableNode found = Find(c, id);
                if (!found.IsNull)
                {
                    return found;
                }
            }

            return default;
        }
    }

    private static readonly (int, int, int) Red = (255, 0, 0);
    private static readonly (int, int, int) Green = (0, 128, 0);
    private static readonly (int, int, int) White = (255, 255, 255);

    private static (ViewTransitionEventKind, ViewTransitionError) Event(ViewTransitionEventKind kind, ViewTransitionError error = ViewTransitionError.None) => (kind, error);

    [Fact]
    public void APseudoElementInheritsFromTheOneAboveItWithNoTransitionRunning()
    {
        var page = new Page("::view-transition-group(box){animation-duration:3s}");

        Assert.Equal("3s", page.Live.GetViewTransitionValue("::view-transition-old(box)", "animation-duration"));
        Assert.Equal("0.25s", page.Live.GetViewTransitionValue("::view-transition-image-pair(root)", "animation-duration"));
    }

    [Fact]
    public void APageAlreadyPaintedShowsTheTransitionAndThenThePageAgain()
    {
        var page = new Page(Paused);
        Assert.Equal(Red, page.Pixel(20, 20));
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Move();
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        // The paused group stays where the box was, though the box has moved.
        Assert.Equal(Red, page.Pixel(20, 20));
        page.Live.ActiveViewTransition!.Skip();
        page.Frame(32);
        Assert.Equal(White, page.Pixel(20, 20));
        Assert.Equal(Green, page.Pixel(120, 20));
    }

    [Fact]
    public void TheRootsStableGuttersStayAboveThePseudoElementTree()
    {
        var page = new Page(Paused + ":root{scrollbar-gutter:stable both-edges;view-transition-name:none}::view-transition{background:green}", ScrollbarMode.Classic);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal(White, page.Pixel(3, 80));
        Assert.Equal(Green, page.Pixel(100, 80));
        Assert.Equal(White, page.Pixel(196, 80));
    }

    [Fact]
    public void ARuleAddedAfterTheStartIsSeenAtOnce()
    {
        var page = new Page(Paused);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Move();
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        MutableNode added = page.Document.CreateElement("style");
        added.AppendChild(page.Document.CreateTextNode("::view-transition-group(box){outline-style:solid}"));
        page.Box.Parent.AppendChild(added);

        Assert.Equal("solid", page.Live.GetViewTransitionValue("::view-transition-group(box)", "outline-style"));
    }

    [Fact]
    public void AKeyframesVarFollowsWhatThePseudoElementInherits()
    {
        var page = new Page("#box{--x:40px}::view-transition-group(root){animation:none}::view-transition-old(*){animation:none;opacity:0}"
            + "::view-transition-new(*){animation:none}html{--x:40px}.far{--x:120px}@keyframes at{from,to{transform:translateX(var(--x))}}"
            + "::view-transition-group(box){animation:at 10s paused}");
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);
        Assert.Equal(Red, page.Pixel(60, 20));

        page.Box.Parent.Parent.SetAttribute("class", "far");
        page.Frame(32);

        Assert.Equal(White, page.Pixel(60, 20));
        Assert.Equal(Red, page.Pixel(140, 20));
    }

    [Fact]
    public void ScriptMayAskForAnimationsAfterTheScopeWasRemoved()
    {
        var page = new Page(Paused);
        MutableNode box = page.Box;
        page.Live.StartViewTransition(box);
        page.Frame(0);
        page.Live.GetActiveViewTransition(box)!.UpdateCallbackSettled(true);
        page.Frame(16);

        box.Remove();

        _ = page.Live.GetAnimations();
        Assert.Equal(string.Empty, page.Live.GetViewTransitionValue("::view-transition-group(absent)", "--x"));
    }

    [Fact]
    public void APointIsOnAPseudoElementOrOnWhatThePageStillShows()
    {
        var page = new Page(Paused + "::view-transition{pointer-events:none}::view-transition-group(*){pointer-events:auto}");
        page.Live.StartViewTransition();
        page.Frame(0);

        // While the update works everything is the document element.
        Assert.Equal("html", page.Live.ElementFromPoint(150, 80).LocalName);
        page.Move();
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        // The group starts where the box was; the box itself, moved, is captured and so not there to hit.
        Assert.Equal("html", page.Live.ElementFromPoint(20, 20).LocalName);
        Assert.NotEqual("div", page.Live.ElementFromPoint(120, 20).LocalName);
        page.Live.ActiveViewTransition!.Skip();
        Assert.Equal("div", page.Live.ElementFromPoint(120, 20).LocalName);
    }

    [Theory]
    [InlineData("", 40, false)]
    [InlineData("::view-transition-group-children(outer){overflow:clip}", 40, true)]
    public void ANestedGroupIsPlacedAndClippedInsideItsContainer(string clip, int beyond, bool clipped)
    {
        // The box is 40px wide from x 10, in a body whose padding box ends at x 30.
        var page = new Page("body{view-transition-name:outer;view-transition-group:contain;width:20px;height:40px;border-left:10px solid rgb(0,0,255)}"
            + Paused + clip);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal((0, 0, 255), page.Pixel(5, 20));
        Assert.Equal(Red, page.Pixel(20, 20));
        Assert.Equal(clipped ? White : Red, page.Pixel(beyond, 20));
        Assert.Equal("10px", page.Live.GetViewTransitionValue("::view-transition-group-children(outer)", "border-left-width"));
        Assert.Equal("matrix(1, 0, 0, 1, 0, 0)", page.Live.GetViewTransitionValue("::view-transition-group(box)", "transform"));
    }

    [Fact]
    public void TheScopeElementMatchesActiveViewTransitionWhileItsTransitionRuns()
    {
        var page = new Page("#box:active-view-transition{color:rgb(0,128,0)} #box:active-view-transition-type(baz){z-index:7}"
            + " body:active-view-transition{color:red} html:active-view-transition{color:red}" + Paused);
        string? Of(MutableNode node, string property) => page.Live.GetResolvedValue(page.Live.NodeOf(node), property);
        string? before = Of(page.Box, "color");

        ViewTransition transition = page.Live.StartViewTransition(page.Box, ["baz"]);
        Assert.Equal("rgb(0, 128, 0)", Of(page.Box, "color"));
        Assert.Equal("7", Of(page.Box, "z-index"));
        Assert.Equal(before, Of(page.Box.Parent, "color"));

        page.Box.SetAttribute("title", "edited");
        page.Frame(0);
        Assert.Equal("7", Of(page.Box, "z-index"));

        transition.Skip();
        Assert.Equal(before, Of(page.Box, "color"));
    }

    [Fact]
    public void AScopedTransitionMovesOnlyWhatIsInItsElementAndShowsOverIt()
    {
        // The scope lies 20px down and clips; its box is captured and moves 100px in the update.
        var page = new Page("#scope{margin-top:20px;width:120px;height:40px;overflow:hidden;background:rgb(0,0,255)}" + Paused);
        MutableNode body = page.Box.Parent;
        MutableNode scope = page.Document.CreateElement("div");
        scope.SetAttribute("id", "scope");
        body.AppendChild(scope);
        scope.AppendChild(page.Box);

        ViewTransition transition = page.Live.StartViewTransition(scope);
        Assert.Same(transition, page.Live.GetActiveViewTransition(scope));
        Assert.Null(page.Live.ActiveViewTransition);
        Assert.Equal([Event(ViewTransitionEventKind.CallUpdateCallback)], page.Frame(0));

        // The scope shows what it showed until the callback's work is taken over.
        page.Move();
        Assert.Equal(Red, page.Pixel(20, 40));
        transition.UpdateCallbackSettled(true);
        Assert.Equal([Event(ViewTransitionEventKind.Ready)], page.Events());
        page.Frame(16);

        // Paused at its start: the old picture where the box was, the scope's background under it.
        Assert.Equal(Red, page.Pixel(20, 40));
        Assert.Equal((0, 0, 255), page.Pixel(60, 40));
        Assert.Equal(White, page.Pixel(20, 10));
        Assert.Equal("40px", page.Live.GetViewTransitionValue(scope, "::view-transition-group(box)", "width"));

        transition.Skip();
        Assert.Null(page.Live.GetActiveViewTransition(scope));
        Assert.Equal(Green, page.Pixel(110, 40));
    }

    [Fact]
    public void ScrollbarsStayAboveThePseudoElements()
    {
        var page = new Page("body{height:400px}::view-transition{background:rgb(0,0,255)}" + Paused, ScrollbarMode.Classic);
        (int, int, int) bar = page.Pixel(192, 60);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.NotEqual((0, 0, 255), bar);
        Assert.Equal(bar, page.Pixel(192, 60));
    }

    [Fact]
    public void TheScopedViewTransitionBoxFillsThePaddingBox()
    {
        var page = new Page("#box{view-transition-name:none;border:5px solid rgb(0,0,255)}#box::view-transition{background:rgb(0,128,0)}#kid{view-transition-name:kid;width:5px;height:5px}" + Paused);
        MutableNode kid = page.Document.CreateElement("div");
        kid.SetAttribute("id", "kid");
        page.Box.AppendChild(kid);
        ViewTransition transition = page.Live.StartViewTransition(page.Box);
        page.Frame(0);
        transition.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal((0, 0, 255), page.Pixel(2, 2));
        Assert.Equal(Green, page.Pixel(7, 7));
        Assert.Equal(Green, page.Pixel(42, 42));
        Assert.Equal((0, 0, 255), page.Pixel(47, 47));
    }

    [Fact]
    public void ACapturedInlineBoxKeepsItsTextInABlockThatIsCapturedToo()
    {
        var page = new Page("#box{view-transition-name:outer;width:100px;margin-top:40px;font:20px/1 sans-serif;background:white}"
            + "#t{view-transition-name:inner;color:rgb(255,0,0)}" + Paused);
        MutableNode span = page.Document.CreateElement("span");
        span.SetAttribute("id", "t");
        span.AppendChild(page.Document.CreateTextNode("MMMM"));
        page.Box.AppendChild(span);
        int before = RedPixels(page);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.True(before > 50);
        Assert.Equal(before, RedPixels(page));

        static int RedPixels(Page page)
        {
            int count = 0;
            for (int y = 40; y < 60; y++)
            {
                for (int x = 0; x < 80; x++)
                {
                    count += page.Pixel(x, y) == Red ? 1 : 0;
                }
            }

            return count;
        }
    }

    [Fact]
    public void TheGroupsOfAVerticalPageKeepTheirWidthAndPlace()
    {
        var page = new Page(":root{writing-mode:vertical-lr}#box{position:fixed;left:-100px;top:0;width:150px;height:20px}" + Paused
            + "::view-transition-group(box){position:fixed;inset-block-end:0;inset-inline-start:0;top:unset;left:unset;transform:unset;animation:unset}");
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        // The group ends at the right edge: from x 50 to 200.
        Assert.Equal(White, page.Pixel(40, 10));
        Assert.Equal(Red, page.Pixel(60, 10));
        Assert.Equal(Red, page.Pixel(190, 10));
        Assert.Equal(White, page.Pixel(60, 30));
    }

    [Fact]
    public void TheRootPictureEndsAtTheViewport()
    {
        // The box reaches 50px below the viewport; the root group is moved up by as much.
        var page = new Page("#box{view-transition-name:none;margin-top:90px;height:60px}::view-transition-group(root){top:-50px}" + Paused);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal(Red, page.Pixel(20, 45));
        Assert.Equal(White, page.Pixel(20, 60));
    }

    [Fact]
    public void AnElementWithANameIsAStackingContext()
    {
        // The later block overlaps the box; as a stacking context the box paints above it, as a positioned one would.
        var page = new Page("#box{margin-bottom:-40px}#other{width:40px;height:40px;background:rgb(0,0,255)}");
        MutableNode other = page.Document.CreateElement("div");
        other.SetAttribute("id", "other");
        page.Box.Parent.AppendChild(other);

        Assert.Equal(Red, page.Pixel(20, 20));
        page.Box.SetAttribute("style", "view-transition-name:none");
        Assert.Equal((0, 0, 255), page.Pixel(20, 20));
    }

    [Theory]
    [InlineData("")]
    [InlineData("transform:translateZ(0)")]
    public void AnElementWithANameIsABackdropRoot(string transform)
    {
        // The child reaches past the box; what it inverts ends at the box, which is a backdrop root.
        var page = new Page("body{background:rgb(0,255,255)}#box{" + transform + "}#f{width:80px;height:10px;backdrop-filter:invert(1)}");
        MutableNode filter = page.Document.CreateElement("div");
        filter.SetAttribute("id", "f");
        page.Box.AppendChild(filter);

        Assert.Equal((0, 255, 255), page.Pixel(20, 5));
        Assert.Equal((0, 255, 255), page.Pixel(60, 5));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("contain:paint", true)]
    public void APictureShowsWhatLiesAroundItsViewBoxUnlessCut(string cut, bool gone)
    {
        // The view box is the lower half of the 40px box, put at the top: the upper half lies above the group.
        var page = new Page("#box{margin-top:30px}" + Paused + "::view-transition-old(box){opacity:0;animation:none}"
            + "::view-transition-new(box){animation:none;object-view-box:inset(20px 0 0 0);object-fit:none;object-position:0 0;" + cut + "}");
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal(Red, page.Pixel(20, 40));
        Assert.Equal(gone ? White : Red, page.Pixel(20, 20));
    }

    [Fact]
    public void AScopeKeepsItsSizeWhileTheUpdateCallbackWorks()
    {
        var page = new Page("#box{width:100px;height:auto;padding:2px}#kid{height:30px}");
        MutableNode kid = page.Document.CreateElement("div");
        kid.SetAttribute("id", "kid");
        page.Box.AppendChild(kid);
        ViewTransition transition = page.Live.StartViewTransition(page.Box);
        page.Frame(0);

        kid.Remove();
        page.Live.Advance(1);
        Assert.Contains("104 x 34]", page.Live.Page.Fragments.Dump(), StringComparison.Ordinal);
        transition.UpdateCallbackSettled(true);
        Assert.Contains("104 x 4]", page.Live.Page.Fragments.Dump(), StringComparison.Ordinal);
    }

    [Fact]
    public void TransitionsOfTwoElementsRunBesideTheDocumentsAndKeepTheirNames()
    {
        var page = new Page("#other{view-transition-scope:all;height:10px}");
        MutableNode other = page.Document.CreateElement("div");
        other.SetAttribute("id", "other");
        page.Box.Parent.AppendChild(other);
        ViewTransition scoped = page.Live.StartViewTransition(other);
        ViewTransition document = page.Live.StartViewTransition();
        page.Frame(0);
        Assert.Equal(ViewTransitionPhase.UpdateCallbackCalled, scoped.Phase);
        Assert.Equal(ViewTransitionPhase.UpdateCallbackCalled, document.Phase);
        other.Remove();
        scoped.UpdateCallbackSettled(true);
        Assert.Contains(Event(ViewTransitionEventKind.ReadyRejected, ViewTransitionError.InvalidState), page.Events());
        document.UpdateCallbackSettled(true);
        Assert.Equal(ViewTransitionPhase.Animating, document.Phase);
    }

    [Fact]
    public void NoTransitionStartsInsideOneThatRuns()
    {
        var page = new Page();
        page.Live.StartViewTransition();
        page.Events();
        ViewTransition inner = page.Live.StartViewTransition(page.Box);
        Assert.Equal(ViewTransitionError.InvalidState, inner.Error);
        Assert.Null(page.Live.GetActiveViewTransition(page.Box));
    }

    [Fact]
    public void AChangeOfViewportSizeSkipsTheTransition()
    {
        var page = new Page();
        ViewTransition transition = page.Live.StartViewTransition();
        page.Frame(0);
        transition.UpdateCallbackSettled(true);
        page.Events();
        page.Live.Resize(150, 100);
        Assert.Equal([Event(ViewTransitionEventKind.Finished)], page.Frame(16));
        Assert.Equal(ViewTransitionError.InvalidState, transition.Error);
        Assert.NotNull(page.Live.GetViewTransitionValue("::view-transition-group( root", "animation-duration"));
    }

    [Fact]
    public void ATransitionRunsThroughItsPhasesAndEnds()
    {
        var page = new Page();
        ViewTransition transition = page.Live.StartViewTransition();
        Assert.Same(transition, page.Live.ActiveViewTransition);
        Assert.Equal(ViewTransitionPhase.PendingCapture, transition.Phase);
        Assert.Equal([Event(ViewTransitionEventKind.CallUpdateCallback)], page.Frame(0));

        // Until the callback's work is taken over, the page shows what it showed.
        page.Move();
        Assert.Equal(Red, page.Pixel(20, 20));
        Assert.Equal(White, page.Pixel(120, 20));

        transition.UpdateCallbackSettled(true);
        Assert.Equal([Event(ViewTransitionEventKind.Ready)], page.Events());
        Assert.Equal(ViewTransitionPhase.Animating, transition.Phase);
        Assert.True(page.Live.IsAnimating);
        Assert.Empty(page.Frame(100));
        Assert.Empty(page.Frame(200));

        List<(ViewTransitionEventKind, ViewTransitionError)> end = page.Frame(400);
        Assert.Equal([Event(ViewTransitionEventKind.Finished)], end);
        Assert.Equal(ViewTransitionPhase.Done, transition.Phase);
        Assert.Null(page.Live.ActiveViewTransition);
        Assert.Equal(Green, page.Pixel(120, 20));
        Assert.Equal(White, page.Pixel(20, 20));
    }

    [Fact]
    public void TheGroupMovesFromTheOldBoxToTheNewOneUnderTheAuthorsTiming()
    {
        var page = new Page("::view-transition-group(box){animation-duration:1s;animation-timing-function:linear}"
            + "::view-transition-old(box){animation:none;opacity:0}::view-transition-new(box){animation:none}");
        ViewTransition transition = page.Live.StartViewTransition();
        page.Frame(0);
        page.Move();
        transition.UpdateCallbackSettled(true);

        // The new picture starts where the old box was, and is half way there half way through.
        page.Frame(0);
        Assert.Equal(Green, page.Pixel(20, 20));
        Assert.Equal(White, page.Pixel(120, 20));
        page.Frame(500);
        Assert.Equal(Green, page.Pixel(70, 20));
        Assert.Equal(White, page.Pixel(20, 20));
        Assert.Contains(Event(ViewTransitionEventKind.Finished), page.Frame(1100));
    }

    [Theory]
    [InlineData("::view-transition-old(*)")]
    [InlineData("html::view-transition-old(.card)")]
    [InlineData(":root::view-transition-old(box)")]
    public void APausedTransitionShowsTheOldPicture(string old)
    {
        var page = new Page(Paused + old + "{animation:none;opacity:1}::view-transition-new(*){animation:none;opacity:0}");
        ViewTransition transition = page.Live.StartViewTransition();
        page.Frame(0);
        page.Move();
        transition.UpdateCallbackSettled(true);
        page.Frame(5000);
        Assert.Equal(Red, page.Pixel(20, 20));
        Assert.Equal(White, page.Pixel(120, 20));
        Assert.Equal(ViewTransitionPhase.Animating, transition.Phase);
    }

    [Fact]
    public void TheViewTransitionBoxIsStyledAndTheRootIsCaptured()
    {
        var page = new Page(Paused + "::view-transition{background:rgb(0,0,255)}::view-transition-group(root){display:none}");
        ViewTransition transition = page.Live.StartViewTransition();
        page.Frame(0);
        transition.UpdateCallbackSettled(true);
        Assert.Equal([Event(ViewTransitionEventKind.Ready)], page.Frame(0));
        Assert.Equal((0, 0, 255), page.Pixel(180, 80));
        Assert.Equal(Red, page.Pixel(20, 20));
        Assert.Equal("html", page.Live.ElementFromPoint(20, 20).LocalName);
        transition.Skip();
        Assert.Equal([Event(ViewTransitionEventKind.Finished)], page.Events());
        Assert.Equal(White, page.Pixel(180, 80));
        Assert.Equal("div", page.Live.ElementFromPoint(20, 20).LocalName);
    }

    [Fact]
    public void TwoElementsWithOneNameSkipTheTransition()
    {
        var page = new Page("body{view-transition-name:box}");
        ViewTransition transition = page.Live.StartViewTransition();
        Assert.Equal(
            [Event(ViewTransitionEventKind.CallUpdateCallback), Event(ViewTransitionEventKind.ReadyRejected, ViewTransitionError.InvalidState), Event(ViewTransitionEventKind.Finished)],
            page.Frame(0));
        Assert.Equal(ViewTransitionPhase.Done, transition.Phase);
        transition.UpdateCallbackSettled(true);
        Assert.Empty(page.Events());
    }

    [Fact]
    public void ANewerTransitionSkipsTheOneBefore()
    {
        var page = new Page();
        ViewTransition first = page.Live.StartViewTransition();
        ViewTransition second = page.Live.StartViewTransition();
        Assert.Equal(ViewTransitionError.Skipped, first.Error);
        Assert.Equal(
            [Event(ViewTransitionEventKind.CallUpdateCallback), Event(ViewTransitionEventKind.ReadyRejected, ViewTransitionError.Skipped), Event(ViewTransitionEventKind.Finished)],
            page.Events());
        Assert.Same(second, page.Live.ActiveViewTransition);
        page.Frame(0);
        second.UpdateCallbackSettled(false);
        Assert.Equal([Event(ViewTransitionEventKind.ReadyRejected, ViewTransitionError.UpdateFailed), Event(ViewTransitionEventKind.Finished)], page.Events());
        Assert.Null(page.Live.ActiveViewTransition);
    }

    [Fact]
    public void TheDocumentElementMatchesTheActiveTransition()
    {
        var page = new Page("html:active-view-transition-type(slide) body{background:rgb(0,0,255)}");
        ViewTransition transition = page.Live.StartViewTransition(["fade"]);
        Assert.Equal(White, page.Pixel(180, 20));
        transition.Types.Add("slide");
        Assert.Equal((0, 0, 255), page.Pixel(180, 20));
        transition.Skip();
        Assert.Equal(White, page.Pixel(180, 20));
    }

    // A host that paints the page itself (a screenshot) sees the transition too.
    [Fact]
    public void PaintingThePageShowsTheTransition()
    {
        var page = new Page(Paused + "::view-transition-old(*){animation:none;opacity:1}::view-transition-new(*){animation:none;opacity:0}");
        ViewTransition transition = page.Live.StartViewTransition();
        page.Frame(0);
        page.Move();
        transition.UpdateCallbackSettled(true);
        var list = new DisplayList();
        page.Live.Page.Paint(list);
        RgbaImage image = DisplayListRasterizer.Render(list, 200, 100, new RasterOptions());
        Assert.Equal(255, image.Pixels[((20 * image.Width) + 20) * 4]);
        Assert.Equal(0, image.Pixels[(((20 * image.Width) + 20) * 4) + 1]);
    }

    [Theory]
    [InlineData("html{writing-mode:vertical-rl}")]
    [InlineData("html{writing-mode:vertical-lr}")]
    [InlineData("body{writing-mode:vertical-rl}")]
    [InlineData("::view-transition{writing-mode:vertical-rl}::view-transition-group(*){writing-mode:sideways-lr}")]
    public void AVerticalPageHasTransitionsToo(string css)
    {
        var page = new Page(css);
        ViewTransition transition = page.Live.StartViewTransition();
        page.Frame(0);
        transition.UpdateCallbackSettled(true);
        page.Frame(100);
        Assert.Equal(ViewTransitionPhase.Animating, transition.Phase);
        page.Frame(1000);
        Assert.Equal(ViewTransitionPhase.Done, transition.Phase);
    }

    [Fact]
    public void AHeldTransitionFinishesWhenLetGo()
    {
        var page = new Page();
        ViewTransition transition = page.Live.StartViewTransition();
        transition.KeepsAlive = true;
        page.Frame(0);
        transition.UpdateCallbackSettled(true);
        page.Frame(100);
        page.Frame(2000);
        Assert.Equal(ViewTransitionPhase.Animating, transition.Phase);
        transition.KeepsAlive = false;
        page.Frame(2016);
        Assert.Equal(ViewTransitionPhase.Done, transition.Phase);
    }

    [Fact]
    public void AFrameShowsTheTransitionOfItsDocument()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>html,body{margin:0}iframe{display:block;border:0;width:100px;height:60px}</style>"
            + "<div style=\"position:absolute;left:0;top:0;width:100px;height:60px;background:rgb(255,0,0)\"></div><iframe style=\"position:relative\" srcdoc=\"<style>::view-transition-group(*){animation-duration:9s}"
            + "::view-transition-old(*){animation:none;opacity:0}::view-transition-new(*){animation:none}</style>\"></iframe>");
        InteractivePage live = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        live.Repaint(painter, list, new PaintOptions(200, 100));
        Node element = live.ElementFromPoint(50, 30);
        while (element.LocalName != "iframe")
        {
            element = live.ElementFromPoint(50, 30).Parent;
        }

        Assert.True(live.TryGetFramePage(element, out InteractivePage? frame));
        ViewTransition transition = frame!.StartViewTransition();
        live.Advance(0);
        frame.RunViewTransitionSteps();
        transition.UpdateCallbackSettled(true);
        live.Advance(16);
        frame.RunViewTransitionSteps();
        live.Advance(32);

        live.Repaint(painter, list, new PaintOptions(200, 100));
        RgbaImage image = DisplayListRasterizer.Render(list.Current, 200, 100, new RasterOptions());
        Assert.Equal(255, image.Pixels[((30 * image.Width) + 50) * 4]);
        Assert.Equal(0, image.Pixels[(((30 * image.Width) + 50) * 4) + 1]);
    }

    // CSS View Transitions 1 section 7.3: a ::backdrop with a name of its own is captured beside its element.
    [Fact]
    public void ANamedBackdropIsCaptured()
    {
        var page = new Page("dialog{margin:0;border:0;padding:0;width:40px;height:40px;view-transition-name:dialog}"
            + "dialog::backdrop{width:40px;height:40px;background:rgb(0,0,255);view-transition-name:backdrop}" + Paused
            + "::view-transition-group(backdrop){position:fixed;top:50px;left:120px}::view-transition-new(backdrop){animation:unset}");
        MutableNode dialog = page.Document.CreateElement("dialog");
        dialog.SetAttribute("id", "d");
        page.Box.Parent.AppendChild(dialog);
        page.Frame(0);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ShowModal(Ix.Id(page.Live, "d"));
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal((0, 0, 255), page.Pixel(130, 60));
    }

    // CSS View Transitions 1 section 7.9: the group's transform puts the picture where perspective showed the element.
    [Fact]
    public void AGroupStandsWhereThreeDimensionalTransformsPutItsElement()
    {
        var page = new Page("body{perspective:100px}#box{margin:20px 0 0 60px;transform:rotateX(45deg)}" + Paused
            + "::view-transition-new(box){animation:unset}::view-transition-old(box){animation:unset;opacity:0}");
        page.Frame(0);
        (int X, int Y)[] points = [(62, 26), (58, 52), (99, 40), (101, 26), (80, 58)];
        var before = points.Select(p => page.Pixel(p.X, p.Y)).ToList();
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal(before, points.Select(p => page.Pixel(p.X, p.Y)).ToList());
    }

    // CSS Animations 1 section 4.2: the events of a pseudo-element's animations go to its originating element, which names it.
    [Fact]
    public void ThePseudoElementsAnimationsSendEvents()
    {
        var page = new Page();
        page.Frame(0);
        var seen = new List<string>();
        page.Live.Events.AddEventListener(EventTarget.Of(page.Live.Page.Document.DocumentElement), "animationstart", e => seen.Add(((AnimationEvent)e).PseudoElement));
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Move();
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);
        page.Frame(16);

        Assert.Contains("::view-transition-group(box)", seen);
        Assert.Contains("::view-transition-new(box)", seen);
    }

    // CSS Transforms 2 section 11: at progress 0 a decomposed matrix is the first one again, its perspective row included.
    [Fact]
    public void APerspectiveMatrixSurvivesDecomposition()
    {
        double[] from = [0.9, 0.1, 0, 0.001, -0.2, 0.8, 0, -0.003, 0, 0, 1, 0, 200, 30, 0, 1];
        double[] to = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 20, 100, 0, 1];
        var result = new double[16];

        Assert.True(OneRender.Animation.TransformMath.InterpolateMatrices(from, to, 0, result));
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(from[i], result[i], 9);
        }
    }

    // The old state has the ::backdrop of a dialog that the update closes.
    [Fact]
    public void ABackdropTheUpdateRemovesKeepsItsOldPicture()
    {
        var page = new Page("dialog{margin:0;border:0;padding:0;width:40px;height:40px;view-transition-name:dialog}"
            + "dialog::backdrop{width:40px;height:40px;background:rgb(0,0,255);view-transition-name:backdrop}" 
            + "::view-transition-group(box){animation-duration:300s}::view-transition-group(backdrop){position:fixed;top:50px;left:120px}::view-transition-old(backdrop){animation:unset;opacity:1}");
        MutableNode dialog = page.Document.CreateElement("dialog");
        dialog.SetAttribute("id", "d");
        page.Box.Parent.AppendChild(dialog);
        page.Frame(0);
        page.Live.ShowModal(Ix.Id(page.Live, "d"));
        page.Frame(16);
        page.Live.StartViewTransition();
        page.Frame(32);
        page.Live.CloseDialog(Ix.Id(page.Live, "d"), "");
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);

        Assert.Contains((ViewTransitionEventKind.Ready, ViewTransitionError.None), page.Events().Concat(page.Frame(48)));
        Assert.Equal((0, 0, 255), page.Pixel(130, 60));
        page.Frame(100);
        page.Frame(600);
        page.Frame(616);
        Assert.Equal((0, 0, 255), page.Pixel(130, 60));
    }

    // CSS View Transitions 1 section 7.3.1: what content-visibility skips is not captured, so its name is free for another element.
    [Fact]
    public void SkippedContentIsNotCaptured()
    {
        var page = new Page("#skip{content-visibility:hidden}#inner{view-transition-name:box}");
        MutableNode skip = page.Document.CreateElement("div");
        skip.SetAttribute("id", "skip");
        MutableNode inner = page.Document.CreateElement("div");
        inner.SetAttribute("id", "inner");
        skip.AppendChild(inner);
        page.Box.Parent.AppendChild(skip);
        page.Frame(0);
        page.Live.StartViewTransition();
        page.Frame(0);
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);

        Assert.Contains((ViewTransitionEventKind.Ready, ViewTransitionError.None), page.Events().Concat(page.Frame(16)));
    }

    // CSS View Transitions 1 section 7.3: the picture of an inline box split over lines shows its piece on every line.
    [Fact]
    public void AnInlineSplitOverLinesIsCapturedWhole()
    {
        var page = new Page("#box{display:none}#wrap{width:40px;font-size:0}#span{view-transition-name:span;font-size:20px;line-height:20px;background:rgb(0,0,255)}"
            + "#span i{display:inline-block;width:40px;height:20px}" + Paused
            + "::view-transition-old(span){animation:unset}"
            // The root picture is left out, so only the span's own picture can show it.
            + "::view-transition{background:white}::view-transition-group(root){display:none}");
        MutableNode wrap = page.Document.CreateElement("div");
        wrap.SetAttribute("id", "wrap");
        MutableNode span = page.Document.CreateElement("span");
        span.SetAttribute("id", "span");
        span.AppendChild(page.Document.CreateElement("i"));
        span.AppendChild(page.Document.CreateElement("i"));
        wrap.AppendChild(span);
        page.Box.Parent.AppendChild(wrap);
        page.Frame(0);
        (int, int, int) first = page.Pixel(20, 10), second = page.Pixel(20, 30);
        page.Live.StartViewTransition();
        page.Frame(0);
        wrap.SetAttribute("style", "display:none");
        page.Live.ActiveViewTransition!.UpdateCallbackSettled(true);
        page.Frame(16);

        Assert.Equal((0, 0, 255), first);
        Assert.Equal((0, 0, 255), second);
        Assert.Equal((first, second), (page.Pixel(20, 10), page.Pixel(20, 30)));
    }
}
