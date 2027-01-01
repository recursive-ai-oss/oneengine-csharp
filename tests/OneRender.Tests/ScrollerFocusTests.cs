using System.Linq;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

// HTML section 6.6.2: a box the user can scroll is a focusable area, so the keyboard can reach content that only scrolling shows.
public class ScrollerFocusTests
{
    private const string Style = "<style>body{margin:0}.s{overflow:auto;width:100px;height:50px}.b{height:200px;width:50px}button{display:block}</style>";

    private static string Scroller(string id, string inner = "", string attributes = "") => $"<div class=s id={id} {attributes}><div class=b>{inner}</div></div>";

    private static List<string> Order(InteractivePage p) => p.GetTabOrder().Select(Ix.IdOf).ToList();

    private static InteractivePage Between(string content) => Ix.Page(Style + "<button id=a></button>" + content + "<button id=z></button>");

    private static void Click(InteractivePage p, double x, double y)
    {
        p.HandlePointer(new PointerInput { Action = PointerAction.Down, X = x, Y = y, Time = 1, Button = 0, Buttons = MouseButtons.Primary, ClickCount = 1 });
        p.HandlePointer(new PointerInput { Action = PointerAction.Up, X = x, Y = y, Time = 2, Button = 0, ClickCount = 1 });
    }

    [Theory]
    [InlineData("")]
    [InlineData("<div tabindex=-1></div>")]
    [InlineData("<button disabled></button>")]
    [InlineData("<button style='display:none'></button>")]
    [InlineData("<div inert><button></button></div>")]
    public void AScrollerWithNothingToTabToIsAStop(string inner) => Assert.Equal(["a", "x", "z"], Order(Between(Scroller("x", inner))));

    [Fact]
    public void AScrollerWithAStopInsideIsPassedOver()
    {
        InteractivePage p = Between(Scroller("x", "<button id=c></button>"));
        Assert.Equal(["a", "c", "z"], Order(p));
        p.Focus(Ix.Id(p, "x"));
        Assert.Equal("x", Ix.IdOf(p.FocusedElement));
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal("c", Ix.IdOf(p.FocusedElement));
    }

    [Fact]
    public void OnlyTheInnermostOfNestedScrollersIsAStop() => Assert.Equal(["a", "y", "z"], Order(Between(Scroller("x", Scroller("y")))));

    [Theory]
    [InlineData("<div class=s id=x><div></div></div>")]
    [InlineData("<div class=s id=x style='overflow:hidden'><div class=b></div></div>")]
    [InlineData("<div class=s id=x style='overflow-y:hidden'><div class=b></div></div>")]
    [InlineData("<div class=s id=x style='visibility:hidden'><div class=b></div></div>")]
    [InlineData("<textarea id=x disabled style='height:20px'>a\n\nb\n\nc</textarea>")]
    [InlineData("<fieldset disabled class=s id=x><div class=b></div></fieldset>")]
    public void ABoxTheUserCannotScrollIsNoStop(string content)
    {
        InteractivePage p = Between(content);
        Assert.Equal(["a", "z"], Order(p));
        p.Focus(Ix.Id(p, "x"));
        Assert.True(p.FocusedElement.IsNull);
    }

    [Fact]
    public void AnOpenDialogThatScrollsIsAStop() =>
        Assert.Equal(["a", "x", "z"], Order(Between("<dialog open id=x class=s style='position:static'><div class=b></div></dialog>")));

    [Fact]
    public void APressDoesNotFocusAScroller()
    {
        InteractivePage p = Ix.Page(Style + Scroller("x"));
        Click(p, 20, 20);
        Assert.True(p.FocusedElement.IsNull);
        p.Focus(Ix.Id(p, "x"));
        Click(p, 20, 20);
        Assert.True(p.FocusedElement.IsNull);

        InteractivePage q = Ix.Page(Style + "<div id=o tabindex=0>" + Scroller("x") + "</div>");
        Click(q, 20, 20);
        Assert.Equal("o", Ix.IdOf(q.FocusedElement));
    }

    [Fact]
    public void ArrowKeysScrollTheScrollerTabReached()
    {
        InteractivePage p = Between(Scroller("x"));
        p.HandleKey(Ix.Key("Tab"));
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal("x", Ix.IdOf(p.FocusedElement));
        p.HandleKey(Ix.Key("ArrowDown"));
        Assert.True(p.Layout.ScrollTop(Ix.Id(p, "x")) > 0);
    }
}
