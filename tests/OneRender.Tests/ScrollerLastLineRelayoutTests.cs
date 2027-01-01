using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// An edit beside a scroll container inside an inline-block is still laid out alone: the scroller gives the inline-block its block-end
// margin edge as its last baseline, which the layout from the change can read.
public class ScrollerLastLineRelayoutTests
{
    private static (InteractivePage Page, MutableDocument Document) Open(string panel, int extra)
    {
        var html = new System.Text.StringBuilder("<!DOCTYPE html><style>body{margin:0;font:14px sans-serif}#app{display:inline-block;width:300px}#panel{height:100px;margin-bottom:7px;" + panel + "}</style><span>x</span><div id=app><div id=panel><div id=list>");
        for (int i = 0; i < 30; i++)
        {
            html.Append("<div>message ").Append(i).Append("</div>");
        }

        for (int i = 0; i < extra; i++)
        {
            html.Append("<div>added</div>");
        }

        html.Append("</div></div></div>");
        for (int i = 0; i < 2000; i++)
        {
            html.Append("<p>other content</p>");
        }

        MutableDocument document = MutableDocument.Parse(html.ToString());
        return (InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 }), document);
    }

    [Theory]
    [InlineData("overflow:auto")]
    [InlineData("overflow:hidden;display:flex;flex-direction:column")]
    public void AnAppendBesideAScrollerInAnInlineBlockIsLaidOutAlone(string panel)
    {
        (InteractivePage page, MutableDocument document) = Open(panel, 0);
        MutableNode list = document.GetElementById("list"), app = document.GetElementById("app");
        _ = page.GetBoundingClientRect(app);
        int alone = 0;
        for (int i = 0; i < 3; i++)
        {
            MutableNode item = document.CreateElement("div");
            item.AppendChild(document.CreateTextNode("added"));
            list.AppendChild(item);
            _ = page.GetBoundingClientRect(app);
            alone += ChangeLayoutCounts.Stops(page) > 0 ? 1 : 0;
        }

        (InteractivePage whole, MutableDocument other) = Open(panel, 3);
        Assert.Equal(whole.GetBoundingClientRect(other.GetElementById("app")), page.GetBoundingClientRect(app));
        Assert.Equal(whole.GetBoundingClientRect(other.GetElementById("list")), page.GetBoundingClientRect(list));
        Assert.Equal(3, alone);
    }
}
