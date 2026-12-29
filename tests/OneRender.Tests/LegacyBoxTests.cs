using System.Globalization;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A <c>-webkit-box</c> is laid out as a flex container that reads the <c>-webkit-box-*</c> properties (Compatibility Standard section 3.4.4).</summary>
public class LegacyBoxTests
{
    // The x and width of each child, as Chrome 156 lays these out.
    [Theory]
    [InlineData("", "<b></b><b></b>", "0 80;80 80")]
    [InlineData("", "<b style='-webkit-box-flex:1'></b><b></b>", "0 20;20 80")]
    [InlineData("", "<b style='flex-shrink:1;flex-grow:1;order:2'></b><b></b>", "0 80;80 80")]
    [InlineData("", "<b style='-webkit-box-flex:1;width:10px'></b><b style='-webkit-box-flex:3;width:10px'></b>", "0 30;30 70")]
    [InlineData("", "<b style='-webkit-box-ordinal-group:2;width:10px'></b><b style='width:10px'></b>", "10 10;0 10")]
    [InlineData("justify-content:center;flex-direction:row-reverse", "<b style='width:10px'></b>", "0 10")]
    [InlineData("-webkit-box-pack:end", "<b style='width:10px'></b>", "90 10")]
    [InlineData("-webkit-box-pack:center", "<b></b><b></b>", "-30 80;50 80")]
    [InlineData("-webkit-box-direction:reverse", "<b style='width:10px'></b><b style='width:10px'></b>", "90 10;80 10")]
    [InlineData("", "<b style='-webkit-box-flex:1;width:auto'>mmmmmmmmmmmmmmmmmmmmmmmm</b>", "0 100")]
    public void ChildrenFollowTheBoxProperties(string box, string children, string expected)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:10px Liberation Sans}#c{display:-webkit-box;width:100px;" + box + "}b{display:block;width:80px}</style><div id=c>" + children + "</div>");
        using InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 300 });
        p.Flush();
        MutableNode body = md.Root.LastChild.LastChild;
        var got = new List<string>();
        for (MutableNode c = body.LastChild.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            var r = p.GetBoundingClientRect(c);
            got.Add(string.Create(CultureInfo.InvariantCulture, $"{r.X:0} {r.Width:0}"));
        }

        Assert.Equal(expected, string.Join(';', got));
    }
}
