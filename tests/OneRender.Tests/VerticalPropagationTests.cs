using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The body's writing mode is the page's (CSS Writing Modes 4 section 8), and stays so as scripts change it.</summary>
public class VerticalPropagationTests
{
    private const string Html = "<!DOCTYPE html><html><head><style>body{margin:8px;font:16px Liberation Sans}</style></head><body style='writing-mode:vertical-rl'></body></html>";

    private static InteractivePage Make(MutableDocument md) =>
        InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 640, ViewportHeight = 360 });

    private static MutableNode Body(MutableDocument md)
    {
        for (MutableNode n = md.Root.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.Kind == NodeKind.Element && c.LocalName == "body")
                {
                    return c;
                }
            }
        }

        throw new InvalidOperationException("body");
    }

    private static MutableNode InsertText(MutableDocument md)
    {
        MutableNode body = Body(md);
        MutableNode text = md.CreateTextNode("This text must be horizontal.");
        body.Parent.InsertBefore(text, body);
        return body;
    }

    private static byte[] Paint(InteractivePage p)
    {
        var list = new DisplayList();
        p.Page.Paint(list, null);
        return DisplayListRasterizer.Render(list, 640, 360).Pixels;
    }

    [Fact]
    public void TextBesideTheBodyFollowsTheBodyWhenItsModeChanges()
    {
        var md = MutableDocument.Parse(Html);
        InteractivePage p = Make(md);
        MutableNode body = InsertText(md);
        p.Flush();
        _ = p.Layout.GetBoundingClientRect(p.NodeOf(body));
        body.SetAttribute("style", "writing-mode: horizontal-tb");
        p.Flush();

        var other = MutableDocument.Parse(Html);
        InsertText(other).SetAttribute("style", "writing-mode: horizontal-tb");
        InteractivePage fresh = Make(other);

        Assert.Equal(fresh.Layout.GetBoundingClientRect(fresh.NodeOf(Body(other))), p.Layout.GetBoundingClientRect(p.NodeOf(body)));
        Assert.Equal(Paint(fresh), Paint(p));
    }
}
