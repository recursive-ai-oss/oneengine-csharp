using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Computed values of calculations: tree counting carried by var(), NaN and percentages.</summary>
public class ComputedCalcTests
{
    private static HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };

    [Fact]
    public void TreeCountingInAnUnregisteredPropertyCountsWhereItIsUsed()
    {
        MutableDocument md = MutableDocument.Parse("<style>p{--j:sibling-index();rotate:calc(var(--j) * 10deg)}</style><body><div id=d><p id=a></p><p id=b></p></div>");
        InteractivePage page = InteractivePage.Create(md, Options());
        string? Rotate(string id) => page.GetResolvedValue(md.GetElementById(id), "rotate");
        Assert.Equal("10deg", Rotate("a"));
        Assert.Equal("20deg", Rotate("b"));

        // A new first child moves both along.
        MutableNode d = md.GetElementById("d");
        d.InsertBefore(md.CreateElement("p"), md.GetElementById("a"));
        Assert.Equal("20deg", Rotate("a"));
        Assert.Equal("30deg", Rotate("b"));
    }

    [Theory]
    [InlineData("#a{width:calc(infinity * 1px - infinity * 1%)}", "width", "0px")]
    [InlineData("@property --p{syntax:'<percentage>';inherits:false;initial-value:calc(10% + 20%)}", "--p", "30%")]
    [InlineData("@property --p{syntax:'<length-percentage>';inherits:false;initial-value:0px}#a{--p:calc(10% + 20%)}", "--p", "30%")]
    public void ComputedValues(string css, string property, string expected)
    {
        InteractivePage page = InteractivePage.Create("<style>" + css + "</style><div id=a></div>", Options());
        Assert.Equal(expected, page.GetResolvedValue(Ix.Id(page, "a"), property));
    }
}
