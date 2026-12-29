using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using OneRender.Image;
using OneRender.Interaction;

namespace OneRender.Tests;

// CSS Transforms 1: an element of an inline svg has no box, and its resolved transform values come from its reference box.
public class SvgResolvedTransformTests
{
    [Theory]
    [InlineData("a", "transform", "matrix(1, 0, 0, 1, 50, 50)")]
    [InlineData("b", "transform", "matrix(1, 0, 0, 1, 150, 75)")]
    [InlineData("c", "transform", "matrix(1, 0, 0, 1, 25, 25)")]
    [InlineData("a", "transform-origin", "50px 50px")]
    [InlineData("b", "transform-origin", "0px 0px")]
    public void PercentagesResolveAgainstTheReferenceBox(string id, string property, string expected)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>rect{transform:translate(50%,50%)}#a{transform-box:fill-box;transform-origin:50% 50%}</style>"
            + "<svg><rect id=a x=50 y=50 width=100 height=100 /><rect id=b width=10 height=10 />"
            + "<svg viewBox='0 0 50 50' x=100 width=100 height=100><rect id=c width=10 height=10 /></svg></svg>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        Assert.Equal(expected, page.GetResolvedValue(doc.Root.QuerySelector("#" + id)!, property));
    }

    [Fact]
    public void AnAnimatedTransformReadsAsItsListOfFunctionsWhereTheComputedValueIsAsked()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes k{from{transform:translateX(0%)}to{transform:translateX(50%)}}"
            + "#a{width:100px;animation:k 2s linear -1s paused}</style><div id=a></div>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()), new InteractionOptions { AnimationStartTime = 0 });
        MutableNode a = doc.Root.QuerySelector("#a")!;
        Assert.Equal("translate(25%, 0px)", page.GetAnimatedComputedValue(a, "transform"));
        Assert.Equal("matrix(1, 0, 0, 1, 25, 0)", page.GetAnimatedValue(a, "transform"));
    }
}
