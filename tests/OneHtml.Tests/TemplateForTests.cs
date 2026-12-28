using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

// HTML "content patching": <template for> replaces the range its processing instructions mark.
public sealed class TemplateForTests
{
    [Theory]
    [InlineData("<div><?marker name='a'></div><template for=a><b>x</b></template>", "<div><b>x</b></div>")]
    [InlineData("<div>1<?start name='a'>old<i></i><?end>2</div><template for=a>new<b></b></template>", "<div>1new<b></b>2</div>")]
    [InlineData("<div><?start name='a'>old</div><template for=a>new</template>", "<div>new</div>")]
    [InlineData("<div><?start name=\"a\"?><?start name='b'?>x<?end?>y<?end?>z</div><template for=a>n</template>", "<div>nz</div>")]
    [InlineData("<div><?marker name='a'></div><template for=a>1<?marker name='b'></template><template for=b>2</template>", "<div>12</div>")]
    [InlineData("<div><?marker name='a'></div><template for=a shadowrootmode=no><p>x</p></template>", "<div><p>x</p></div>")]
    [InlineData("<div><?start name='a'>old</div><template for=a>new", "<div>new</div>")]
    [InlineData("<table><tbody><?marker name='a'></tbody></table><template for=a><tr><td>c</td></tr></template>", "<table><tbody><tr><td>c</td></tr></tbody></table>")]
    public void A_patch_goes_where_its_markers_are(string html, string expected)
    {
        Assert.Equal(expected, Body(MutableDocument.Parse("<!DOCTYPE html><body>" + html)));

        var parser = new IncrementalParser(new IncrementalParserOptions());
        foreach (char c in "<!DOCTYPE html><body>" + html)
        {
            parser.Feed(c.ToString());
        }

        parser.End();
        Assert.Equal(expected, Body(parser.Document));
    }

    [Theory]
    [InlineData("<template for=a><b>x</b></template>")]
    [InlineData("<?marker name='b'><template for=a>x</template>")]
    [InlineData("<?marker name='a'><template for=\"\">x</template>")]
    [InlineData("<?marker name='a' x><template for=a>x</template>")]
    [InlineData("<?marker name='a'><template for=a sanitize><script></script></template>")]
    public void A_template_that_finds_no_markers_is_an_ordinary_template(string html)
    {
        Assert.Contains("<template", Body(MutableDocument.Parse("<!DOCTYPE html><body>" + html)));
    }

    private static string Body(MutableDocument document) => document.SerializeChildren(document.Root.QuerySelector("body"));
}
