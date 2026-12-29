using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Animations and transitions on <c>::marker</c> and <c>::backdrop</c> (CSS Pseudo-Elements 4, CSS Position 4).</summary>
public class PseudoElementAnimationTests
{
    private static (InteractivePage Page, MutableDocument Document) Open(string html)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html>" + html);
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        return (page, md);
    }

    [Theory]
    [InlineData("content: ''; ")]
    [InlineData("")]
    public void AMarkerRunsItsAnimation(string content)
    {
        (InteractivePage page, MutableDocument md) = Open("<style>#t{display:list-item;list-style-position:inside}#t::marker{" + content
            + "animation:c 10s linear}@keyframes c{from{color:rgb(0,0,0)}to{color:rgb(0,200,0)}}</style><div id=t>x</div>");
        page.Advance(5000);
        MutableNode t = md.GetElementById("t");
        PageAnimation a = Assert.Single(page.GetAnimations(t, true));
        Assert.Equal(PseudoElementTarget.Marker, a.PseudoElement);
        Assert.Equal("rgb(0, 100, 0)", page.GetResolvedValue(t, "color", PseudoElementTarget.Marker));

        t.SetAttribute("style", "display:block");
        page.Flush();
        page.Advance(5100);
        Assert.Empty(page.GetAnimations(t, true));
    }

    [Fact]
    public void ABackdropAnimationStartsAgainEachTimeTheDialogIsShown()
    {
        (InteractivePage page, MutableDocument md) = Open("<style>dialog[open]::backdrop{animation:o 1s}@keyframes o{from{opacity:0}}</style><dialog id=d>x</dialog>");
        MutableNode d = md.GetElementById("d");
        for (int i = 0; i < 2; i++)
        {
            RecursiveAI.OneHtml.Node dialog = page.Page.Document.GetElementById("d");
            page.ShowModal(dialog);
            page.Flush();
            page.Advance((i * 2000) + 100);
            PageAnimation a = Assert.Single(page.GetAnimations(d, true));
            Assert.Equal(PseudoElementTarget.Backdrop, a.PseudoElement);
            page.Advance((i * 2000) + 1500);
            page.CloseDialog(page.Page.Document.GetElementById("d"));
            page.Flush();
            Assert.Empty(page.GetAnimations(d, true));
        }
    }

    [Fact]
    public void AnimationsOfAnElementAndItsPseudoElementsAreListedInCompositeOrder()
    {
        (InteractivePage page, _) = Open("<style>#t{display:list-item}#t::after{content:'a';animation:c 10s}#t::before{content:'b';animation:c 10s}"
            + "#t::marker{animation:c 10s}#t,#u{animation:c 10s}@keyframes c{from{color:red}}</style><div id=t>x</div><div id=u>y</div>");
        PseudoElementTarget[] order = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(page.GetAnimations(), a => a.PseudoElement));
        Assert.Equal([PseudoElementTarget.None, PseudoElementTarget.Marker, PseudoElementTarget.Before, PseudoElementTarget.After, PseudoElementTarget.None], order);
    }

    [Theory]
    [InlineData("display 100s allow-discrete")]
    [InlineData("display 100s, all allow-discrete 100s")]
    public void ADisplayTransitionKeepsTheOtherTransitionsRunning(string display)
    {
        (InteractivePage page, MutableDocument md) = Open("<div id=t style='margin-left:0px'>x</div>");
        MutableNode t = md.GetElementById("t");
        t.SetAttribute("style", "transition:margin-left 100s;margin-left:1000px");
        page.Flush();
        page.Advance(1000);
        t.SetAttribute("style", "transition:margin-left 100s, " + display + ";margin-left:1000px;display:none");
        page.Flush();
        Assert.NotEqual("1000px", page.GetResolvedValue(t, "margin-left"));
        page.Advance(2000);
        Assert.NotEqual("1000px", page.GetResolvedValue(t, "margin-left"));
    }

    [Fact]
    public void AScriptAnimationThatReturnsDisplayToBlockBringsTheBoxBack()
    {
        (InteractivePage page, MutableDocument md) = Open("<style>#t{width:100px;height:100px}</style><div id=t></div>");
        MutableNode t = md.GetElementById("t");
        page.Animate(t, [new AnimationKeyframe { Offset = 0 }.Set("display", "none"), new AnimationKeyframe { Offset = 0.3 }.Set("display", "none"),
            new AnimationKeyframe { Offset = 1 }.Set("display", "block")], new AnimationTiming { Duration = 200, Iterations = double.PositiveInfinity });
        void At(int time, int width)
        {
            page.Advance(time);
            page.Flush();
            Assert.Equal(width, page.GetBoundingClientRect(t).Width);
        }

        At(10, 0);
        At(130, 100);
        At(210, 0);
        At(330, 100);
        for (int time = 26; time <= 138; time += 16)
        {
            page.Advance(time);
            page.Flush();
        }

        Assert.Equal(100, page.GetBoundingClientRect(t).Width);
    }
}
