using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace OneHtml.Tests;

// CSS Color 5: the computed value of light-dark() with images is the chosen one, and none chosen is an image of transparent black.
public class LightDarkImageTests
{
    [Theory]
    [InlineData("light-dark(none, url(d.png))", "image(rgba(0, 0, 0, 0))")]
    [InlineData("light-dark(url(l.png), url(d.png))", "url(l.png)")]
    [InlineData("light-dark(none, none)", "image(rgba(0, 0, 0, 0))")]
    [InlineData("url(x), light-dark(linear-gradient(red, blue), none)", "url(x), linear-gradient(rgb(255, 0, 0), rgb(0, 0, 255))")]
    public void TheImageOfTheUsedSchemeIsComputed(string specified, string computed)
    {
        Document document = Document.Parse("<div id=t style=\"background-image: " + specified + "\"></div>");
        Assert.Equal(computed, DocumentStyles.Create(document).GetStyle(document.GetElementById("t")).GetComputedValue("background-image"));
    }
}
