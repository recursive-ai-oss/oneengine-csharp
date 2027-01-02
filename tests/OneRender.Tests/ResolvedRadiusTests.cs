using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The resolved value of <c>border-radius</c> is written from the computed corners.</summary>
public class ResolvedRadiusTests
{
    [Theory]
    [InlineData("5em", "200px")]
    [InlineData("5em / 1px 2% 3px 4%", "200px / 1px 2% 3px 4%")]
    [InlineData("1px 2px", "1px 2px")]
    [InlineData("calc(10% + 1px) 2px calc(10% + 1px)", "calc(10% + 1px) 2px")]
    public void IsTheShortestTextOfTheCorners(string written, string resolved)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("<!DOCTYPE html><style>#a{font-size:40px;border-radius:" + written + "}</style><div id=a></div>"), new HtmlPageOptions(FontProviders.CreateDefault()));
        Assert.Equal(resolved, p.GetResolvedValue(Ix.Id(p, "a"), "border-radius"));
    }
}
