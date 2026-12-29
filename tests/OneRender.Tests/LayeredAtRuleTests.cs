using OneRender.Image;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>@property</c> and <c>@font-face</c> follow the cascade layer order (CSS Cascade 5 section 6.4).</summary>
public sealed class LayeredAtRuleTests
{
    private static string Dump(string html)
    {
        HtmlPage page = HtmlPage.Create("<!DOCTYPE html><style>body{margin:0}</style>" + html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        return page.Fragments.Dump();
    }

    [Theory]
    [InlineData("@property --w{syntax:'<length>';inherits:false;initial-value:30px} @layer{@property --w{syntax:'<length>';inherits:false;initial-value:50px}}")]
    [InlineData("@layer a,b; @layer b{@property --w{syntax:'<length>';inherits:false;initial-value:30px}} @layer a{@property --w{syntax:'<length>';inherits:false;initial-value:50px}}")]
    public void ThePropertyRuleOfTheStrongerLayerRegisters(string css) =>
        Assert.Contains("box div [0, 0, 30 x 10]", Dump("<style>" + css + "</style><div style='width:var(--w);height:10px'></div>"), StringComparison.Ordinal);
}
