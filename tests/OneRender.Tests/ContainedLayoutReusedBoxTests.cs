using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Sizes that depend on a height are noted by box number. A box that stops being what was noted, or a new one in its number, must not be checked against the note: it
/// note would read as changed for ever, and every later change would lay out the whole page.
/// </summary>
[Collection("ContainedLayoutSwitch")]
public class ContainedLayoutReusedBoxTests
{
    [Fact]
    public void ABoxThatIsNoLongerWhatWasNotedDoesNotTurnEveryChangeIntoAPageLayout()
    {
        var rows = new StringBuilder();
        for (int i = 0; i < 1200; i++)
        {
            rows.Append("<div class=row>Row ").Append(i).Append(" and the words after it</div>");
        }

        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}.row{height:20px}.box{overflow:hidden}#host{width:max-content}.wide{letter-spacing:1px}"
            + "#w{display:flex;flex-direction:column;flex-wrap:wrap;height:40px}#w.plain{display:block;height:auto}</style>"
            + "<div class=box id=host><div id=w><div>one</div></div></div><div class=box><div class=row><span id=s>Small</span> words</div></div>" + rows);
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 400 });
        _ = p.Page.Fragments;

        // The same box number, now a block: what was noted for the wrapping column says nothing about it.
        md.Root.QuerySelector("#w").SetAttribute("class", "plain");
        double t = 1000;
        p.Advance(t += 16);
        _ = p.Page.Fragments;

        MutableNode span = md.Root.QuerySelector("#s");
        for (int i = 0; i < 4; i++)
        {
            span.SetAttribute("class", i % 2 == 0 ? "wide" : string.Empty);
            p.Advance(t += 16);
            _ = p.Page.Fragments;
        }

        Assert.Equal(4, p.Page.Updater!.ContainedLayouts);
    }
}
