using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

// CSS UI 4 section 6.1: the room a drop-down keeps for its widget is not part of the padding script reads.
public class SelectPaddingQueryTests
{
    [Theory]
    [InlineData("padding-left")]
    [InlineData("padding-right")]
    [InlineData("padding-top")]
    public void TheAuthorsPaddingIsRead(string property)
    {
        InteractivePage p = InteractivePage.Create("<select id=s style='padding:10px'><option>a</select>", new HtmlPageOptions(FontProviders.CreateDefault()));
        Assert.Equal("10px", p.GetResolvedValue(p.Page.Document.GetElementById("s"), property));
    }
}
