using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Style;
using Xunit;

namespace OneRender.Tests;

/// <summary>A discrete transition of display starts when a state hides the element, though the page is restyled where it stands.</summary>
public class DisplayTransitionTests
{
    [Theory]
    [InlineData("display:block", "display:none", "allow-discrete", "Block")]
    [InlineData("display:block", "display:none", "normal", "None")]
    public void AStateThatHidesAnElementHoldsItsBoxForTheTransition(string before, string after, string behavior, string shown)
    {
        InteractivePage p = InteractivePage.Create(
            "<!doctype html><div id=a tabindex=0><div>x</div></div><style>#a{" + before + "}#a:focus{transition-duration:100s;transition-delay:-50s;"
            + "transition-property:display;transition-behavior:" + behavior + ";" + after + "}</style>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        RecursiveAI.OneHtml.Node a = p.Page.Document.GetElementById("a");
        p.Advance(0);
        p.Focus(a);
        p.Advance(0);
        Assert.Equal(shown, p.Page.Styled.FindBySource(a.Index).Values.Display.IsNone ? "None" : "Block");
    }

    [Fact]
    public void AllWithAllowDiscreteStartsOnlyForWhatChanged()
    {
        InteractivePage p = InteractivePage.Create(
            "<!doctype html><div id=a tabindex=0>x</div><style>#a{float:left;outline:none;transition:all 1s allow-discrete}#a:focus{float:right}</style>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        p.Advance(0);
        p.Focus(p.Page.Document.GetElementById("a"));
        p.Advance(0);
        Assert.Equal(["float"], p.GetAnimations().Select(a => a.TransitionProperty));
    }

    // CSS Containment 2 section 4: while content-visibility moves to or from hidden, the contents are not skipped until the hidden end.
    [Theory]
    [InlineData("visible", "hidden", -90, ContentVisibilityKind.Visible)]
    [InlineData("hidden", "visible", -10, ContentVisibilityKind.Visible)]
    public void ContentVisibilityStaysShownBetweenTheEndsOfItsTransition(string before, string after, int delay, ContentVisibilityKind shown)
    {
        InteractivePage p = InteractivePage.Create(
            "<!doctype html><div id=a tabindex=0><div>x</div></div><style>#a{content-visibility:" + before + "}#a:focus{transition:content-visibility 100s linear "
            + delay + "s allow-discrete;content-visibility:" + after + "}</style>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        RecursiveAI.OneHtml.Node a = p.Page.Document.GetElementById("a");
        p.Advance(0);
        p.Focus(a);
        p.Advance(0);
        Assert.Equal(shown, p.Page.Styled.FindBySource(a.Index).Values.ContentVisibility);
    }
}
