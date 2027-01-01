using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>@keyframes inside a container query are defined whether or not the query holds (CSS Conditional Rules 5, container queries).</summary>
public class KeyframesInGroupRuleTests
{
    [Theory]
    [InlineData("@container (min-width:99999px)")]
    [InlineData("@container (min-width:1px)")]
    [InlineData("@scope (body)")]
    public void CustomPropertiesAnimateFromKeyframesInsideARule(string rule)
    {
        string html = Ix.Head.Replace("</style>", rule + "{@keyframes k{from{--p:yes}to{--p:yes}}}#a{animation:k 10s}</style>", StringComparison.Ordinal)
            + "<div id=a></div></body></html>";
        InteractivePage p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        p.Advance(100);
        Assert.Equal("yes", p.GetResolvedValue(Ix.Id(p, "a"), "--p"));
    }
}
