using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Which elements a view transition captures and how their pictures look (CSS View Transitions 1 section 7, 2 sections 3 and 4).</summary>
public class ViewTransitionCaptureRulesTests
{
    // Pictures of the old state hidden and everything held at its start, so a frame shows the new state where the transition began.
    private const string Still = "::view-transition-group(*){animation-play-state:paused}::view-transition-old(*){animation:none;opacity:0}"
        + "::view-transition-new(*){animation:none}";

    private sealed class Page
    {
        private readonly Painter _painter = new();
        private readonly RetainedDisplayList _list = new();

        public Page(string css, string body)
        {
            Document = MutableDocument.Parse("<!DOCTYPE html><html><head><style>html,body{margin:0;background:white}" + css + "</style></head><body>" + body + "</body></html>");
            Live = InteractivePage.Create(Document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100, Scrollbars = ScrollbarMode.Hidden });
        }

        public MutableDocument Document { get; }

        public InteractivePage Live { get; }

        public MutableNode Node(string id) => Find(Document.Root, id);

        // Takes both states and returns the first animated frame's time.
        public void Run(ViewTransition transition, Action? update = null)
        {
            Live.Advance(0);
            Live.RunViewTransitionSteps();
            update?.Invoke();
            transition.UpdateCallbackSettled(true);
            Live.Advance(16);
            Live.RunViewTransitionSteps();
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

    [Fact]
    public void TheElementOfAScopedTransitionTakesPartAsRoot()
    {
        var page = new Page("#s{width:40px;height:40px;background:red}#s::view-transition-group(root){animation-play-state:paused}"
            + "#s::view-transition-old(root){animation:none}#s::view-transition-new(root){animation:none;opacity:0}", "<div id=s></div>");
        MutableNode scope = page.Node("s");
        page.Run(page.Live.StartViewTransition(scope), () => scope.SetAttribute("style", "background:green"));
        Assert.Equal(Red, page.Pixel(20, 20));
    }

    [Fact]
    public void AScopeMayDeclineToTakePart()
    {
        var page = new Page("#s{width:40px;height:40px;background:red;view-transition-name:none}", "<div id=s></div>");
        MutableNode scope = page.Node("s");
        page.Run(page.Live.StartViewTransition(scope), () => scope.SetAttribute("style", "background:green"));
        Assert.Equal(Green, page.Pixel(20, 20));
    }

    [Fact]
    public void NamesDeclaredInAShadowTreeAreNotTheDocumentsNames()
    {
        var page = new Page(Still + ":root{view-transition-name:none}::view-transition-group(*){background:blue}",
            "<div id=host><template shadowrootmode=open><style>div{width:40px;height:40px;background:green;view-transition-name:inner}</style><div></div></template></div>");
        page.Run(page.Live.StartViewTransition());
        Assert.Equal(Green, page.Pixel(20, 20));
    }

    [Theory]
    [InlineData("<div part=p style=\"view-transition-class: c\"></div>", "")]
    [InlineData("<div part=p></div>", "div{view-transition-class:c}")]
    public void ClassesDeclaredInAShadowTreeAreNotTheDocumentsClasses(string part, string inner)
    {
        var page = new Page(Still + ":root{view-transition-name:none}::part(p){view-transition-name:p}::view-transition-group(*){background:green}"
            + "::view-transition-group(p.c){background:red}::view-transition-new(*){opacity:0}",
            "<div id=host><template shadowrootmode=open><style>div{width:40px;height:40px}" + inner + "</style>" + part + "</template></div>");
        page.Run(page.Live.StartViewTransition());
        Assert.Equal(Green, page.Pixel(20, 20));
    }

    [Fact]
    public void AScopesDeclaredGroupBeatsTheUserAgentsContainment()
    {
        var page = new Page("#s{width:20px;height:20px;overflow:clip;view-transition-group:normal}#i{view-transition-name:i;width:40px;height:20px;background:green}"
            + "#s::view-transition-group(*){animation-play-state:paused}#s::view-transition-old(*){animation:none;opacity:0}#s::view-transition-new(*){animation:none}",
            "<div id=s><div id=i></div></div>");
        page.Run(page.Live.StartViewTransition(page.Node("s")));
        Assert.Equal(Green, page.Pixel(30, 10));
    }

    [Fact]
    public void AScopeThatDoesNotHoldItsGroupsDoesNotClipThem()
    {
        var page = new Page("#s{width:20px;height:20px;background:blue;view-transition-group:normal}#s.after{overflow:clip}#i{view-transition-name:i;width:20px;height:20px;position:relative;top:10px;background:green}"
            + "#s::view-transition-group(*){animation-play-state:paused}#s::view-transition-old(*){animation:none}#s::view-transition-new(*){animation:none;opacity:0}",
            "<div id=s><div id=i></div></div>");
        page.Run(page.Live.StartViewTransition(page.Node("s")), () => page.Node("s").SetAttribute("class", "after"));
        Assert.Equal(Green, page.Pixel(10, 25));
        Assert.Equal(Green, page.Pixel(10, 15));
    }

    [Fact]
    public void TheUserAgentKeyframesAreThereForThePage()
    {
        var page = new Page("#a{width:40px;height:40px;background:red;animation:-ua-view-transition-fade-out 1ms forwards}", "<div id=a></div>");
        page.Live.Advance(0);
        page.Live.Advance(100);
        Assert.Equal(White, page.Pixel(20, 20));
    }

    [Fact]
    public void ACapturedElementStaysFlatWhenItsNameGoes()
    {
        var page = new Page(Still + ":root{view-transition-name:none}#p{position:relative;width:40px;height:40px;background:red;transform-style:preserve-3d}"
            + ".named{view-transition-name:t}#c{position:absolute;inset:0;background:green;transform:translateZ(-50px)}", "<div id=p class=named><div id=c></div></div>");
        page.Run(page.Live.StartViewTransition());
        page.Node("p").RemoveAttribute("class");
        page.Live.Advance(32);
        page.Live.RunViewTransitionSteps();
        Assert.Equal(Green, page.Pixel(20, 20));
    }

    [Fact]
    public void AFragmentedElementIsNotCaptured()
    {
        var page = new Page(":root{view-transition-name:none}#cols{columns:2;height:40px;width:100px;column-fill:auto}#t{view-transition-name:t;height:60px;background:green}"
            + "::view-transition-group(t){background:red;animation-play-state:paused}", "<div id=cols><div id=t></div></div>");
        page.Run(page.Live.StartViewTransition());
        Assert.Equal(Green, page.Pixel(20, 20));
    }

    [Fact]
    public void APictureAtItsOwnSizeLandsOnWholePixels()
    {
        var page = new Page(Still + ":root{view-transition-name:none}#b{view-transition-name:b;margin-left:10.4px;width:20.2px;height:20px;background:green}", "<div id=b></div>");
        var before = new (int, int, int)[] { page.Pixel(9, 10), page.Pixel(10, 10), page.Pixel(30, 10), page.Pixel(31, 10) };
        page.Run(page.Live.StartViewTransition());
        (int, int, int)[] after = [page.Pixel(9, 10), page.Pixel(10, 10), page.Pixel(30, 10), page.Pixel(31, 10)];
        Assert.Equal(before, after);
    }

    [Fact]
    public void AGroupThatAsksForNoHolderStaysAtTheTop()
    {
        var page = new Page(Still + ":root{view-transition-name:none}#o{view-transition-name:o;view-transition-group:contain;width:20px;height:20px}"
            + "#i{view-transition-name:i;view-transition-group:none;width:40px;height:20px;background:green}::view-transition-group-children(o){overflow:clip}",
            "<div id=o><div id=i></div></div>");
        page.Run(page.Live.StartViewTransition());
        Assert.Equal(Green, page.Pixel(30, 10));
    }

    [Fact]
    public void AnElementScaledToNothingHasNoOldPicture()
    {
        var page = new Page(":root{view-transition-name:none}#b{view-transition-name:b;width:40px;height:40px;background:green;transform:scale(0)}"
            + "::view-transition-group(*){animation-play-state:paused}::view-transition-old(*){animation:none}::view-transition-new(*){animation:none;opacity:0}", "<div id=b></div>");
        page.Run(page.Live.StartViewTransition(), () => page.Node("b").SetAttribute("style", "transform:none"));
        Assert.Equal(White, page.Pixel(20, 20));
    }
}
