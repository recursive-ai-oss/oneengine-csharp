using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>A container condition in viewport units, or in container units with no container to answer them, follows a resize.</summary>
public class ContainerViewportResizeTests
{
    private const string Html =
        "<style>#vw,#vh{container-type:inline-size;width:100px}#c{container-type:size;width:32px;height:32px}"
        + "@container (min-width:50vw){#vw span{color:lime}}@container (min-width:100vw){#vw span{color:red}}"
        + "@container (min-width:50vh){#vh span{color:lime}}@container (min-width:100vh){#vh span{color:red}}"
        + "#t{color:lime}@container (height = 10cqh){#t{color:blue}}</style>"
        + "<div id=vw><span>g</span></div><div id=vh><span>g</span></div><div id=c><div id=t>x</div></div>";

    private static InteractivePage Page(int width, int height) =>
        InteractivePage.Create(Html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = width, ViewportHeight = height });

    [Fact]
    public void ResizedPageEqualsAFreshPage()
    {
        InteractivePage page = Page(100, 100);
        foreach ((int width, int height) in new[] { (200, 100), (200, 200), (300, 320), (300, 400), (100, 100) })
        {
            page.Resize(width, height);
            Assert.Equal(Page(width, height).Page.Styled.Dump(), page.Page.Styled.Dump());
        }
    }
}
