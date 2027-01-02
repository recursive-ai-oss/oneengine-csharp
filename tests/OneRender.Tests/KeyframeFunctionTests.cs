using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// CSS Mixins 1 with CSS Scoping 1: a custom function called in @keyframes is the one the keyframes rule's tree sees.
public class KeyframeFunctionTests
{
    [Theory]
    [InlineData("", "width: --from()", "width: --to()", "")]
    [InlineData("@property --length { syntax: '<length>'; inherits: false; initial-value: 0px }", "--length: --from()", "--length: --to()", "width: var(--length)")]
    [InlineData("@property --length { syntax: '<length>'; inherits: false; initial-value: 0px }", "--length: 0px", "--length: 100px", "width: var(--length)")]
    public void KeyframesInAShadowTreeCallItsFunctions(string registration, string from, string to, string uses)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>" + registration + "@function --from() { result: 1000px }</style><body style='margin:0'>"
            + "<section id=h style=display:inline-block><template shadowrootmode=open><style>@function --from() { result: 0px } @function --to() { result: 100px }"
            + "@keyframes grow { from { " + from + " } to { " + to + " } } div { height: 5px; animation: grow 1000s -400s linear paused; " + uses + " }"
            + "</style><div></div></template></section>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.Advance(0);

        Assert.Equal(40, p.Layout.OffsetWidth(Ix.Id(p, "h")));
    }
}
