using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>What is put inside an inline svg writes that drawing again, not the page, and an edited page equals a fresh one.</summary>
public class SvgInsertionInPlaceTests
{
    private const string Svg = "http://www.w3.org/2000/svg";

    private const string Page = "<!DOCTYPE html><style>rect{fill:green}g.on rect{fill:blue}.f{filter:url(#f);width:40px;height:40px;background:red}</style>"
        + "<body><p>before</p><div class=f></div><svg id=s width=200 height=100><defs id=d></defs><g id=g><rect id=r width=10 height=10 /></g><text y=50><tspan id=t>a</tspan></text></svg>"
        + "<svg width=50 height=50><use href=#g /></svg><p>after</p>";

    [Theory]
    [InlineData("s", "<rect x=40 width=10 height=10 />")]
    [InlineData("g", "<rect x=40 width=10 height=10 />")]
    [InlineData("g", "<g class=on><g><rect x=40 width=10 height=10 /></g></g>")]
    [InlineData("t", "b")]
    [InlineData("d", "<filter id=f><feFlood flood-color=blue /></filter>")]
    [InlineData("d", "<clipPath id=c><rect width=5 height=5 /></clipPath>")]
    public void ThePageIsNotBuiltAgain(string target, string markup)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 300 };
        MutableDocument md = MutableDocument.Parse(Page);
        InteractivePage p = InteractivePage.Create(md, options);
        p.Flush();
        MutableNode at = md.Root.QuerySelector("#" + target)!;
        MutableNode added = Add(md, at, markup);
        StructuralEditEqualityTests.AssertSameAsFresh(p, md, markup + " put in #" + target, options);
        added.Remove();
        StructuralEditEqualityTests.AssertSameAsFresh(p, md, markup + " taken out of #" + target, options);
        Assert.True(p.MutationRebuildCount == 0, p.LastMutationRebuildReason);
    }

    // The markup as the parser reads it inside an svg, made node by node as a script would.
    private static MutableNode Add(MutableDocument md, MutableNode parent, string markup)
    {
        MutableDocument source = MutableDocument.Parse("<!DOCTYPE html><body><svg>" + markup + "</svg>");
        return Copy(md, parent, source.Root.QuerySelector("svg")!.FirstChild);
    }

    private static MutableNode Copy(MutableDocument md, MutableNode parent, MutableNode from)
    {
        if (from.Kind == NodeKind.Text)
        {
            MutableNode text = md.CreateTextNode(from.Data.ToString());
            parent.AppendChild(text);
            return text;
        }

        MutableNode element = md.CreateElementNS(Svg, from.LocalName);
        foreach (var a in from.Attributes)
        {
            element.SetAttribute(a.LocalName, a.Value);
        }

        for (MutableNode c = from.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            Copy(md, element, c);
        }

        parent.AppendChild(element);
        return element;
    }
}
