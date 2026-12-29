using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A math function is an integer in the counter properties (CSS Lists 3 section 4).</summary>
public class CounterMathTests
{
    [Fact]
    public void AMathFunctionIsTheCountersNumber()
    {
        MutableDocument md = MutableDocument.Parse("<style>span{display:inline-block}#a{counter-reset:a calc(3 + 5)}#a::before{content:counter(a)}"
            + "#b{counter-reset:b 0;counter-increment:b calc(4 + 6)}#b::before{content:counter(b)}</style><span id=a></span><span id=b></span>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        double Width(string id) => page.GetBoundingClientRect(md.GetElementById(id)).Width;
        Assert.Equal("a 8", page.GetResolvedValue(md.GetElementById("a"), "counter-reset"));
        Assert.Equal(2 * Width("a"), Width("b"));
    }

    [Theory]
    [InlineData("counter-reset:c var(--v)")]
    [InlineData("counter-increment:c var(--v)")]
    [InlineData("counter-set:var(--v)")]
    public void AValueThatIsNoCounterListDoesNotFail(string declaration)
    {
        InteractivePage p = InteractivePage.Create("<style>#box{--v:ze(1,2) 3;" + declaration + "}#box::before{content:counter(c)}</style><div id=box>x</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.NotNull(p.GetResolvedValue(Ix.Id(p, "box"), "counter-reset"));
    }
}
