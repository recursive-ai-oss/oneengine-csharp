using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public class BadDeclarationRemnantTests
{
    // CSS Syntax 3, "consume the remnants of a bad declaration": no nested rule restarts inside it. An unmatched ] makes the value invalid.
    [Fact]
    public void An_invalid_custom_property_swallows_what_follows_it_in_the_block()
    {
        Document doc = Document.Parse(System.Text.Encoding.UTF8.GetBytes("<!doctype html><style>div {\n .a { color: red }\n --x:hover { ] }\n .b { color: red }\n }</style><div id=d><p class=a id=a>x</p><p class=b id=b>y</p></div>"));
        var s = DocumentStyles.Create(doc);
        Assert.Equal("CanvasText", s.GetStyle(doc.GetElementById("b")).GetPropertyValue("color"));
        Assert.Equal(string.Empty, s.GetStyle(doc.GetElementById("d")).GetPropertyValue("--x"));
    }
}
