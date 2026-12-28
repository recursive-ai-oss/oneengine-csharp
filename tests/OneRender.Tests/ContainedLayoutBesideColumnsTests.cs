using System.Globalization;
using System.Linq;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>An edit beside columns is laid out alone, and gives what a layout of the whole page gives.</summary>
[Collection("ContainedLayoutSwitch")]
public class ContainedLayoutBesideColumnsTests
{
    private const int W = 600, H = 400;

    private static int Alone(InteractivePage p) => p.Page.Updater!.ContainedLayouts + p.Page.Updater.ShiftedLayouts + p.Page.Updater.StructuralLayouts + p.Page.Updater.MovedLayouts;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomEditsBesideColumnsEqualAFreshLayout(int seed)
    {
        var html = new StringBuilder("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}.c{columns:3;column-rule:1px solid}</style><body>");
        for (int s = 0; s < 4; s++)
        {
            html.Append("<div style='height:60px;width:300px;overflow:hidden'><div id=b").Append(s).Append(">one two</div></div><div><div id=p").Append(s)
                .Append(">alpha beta</div></div><div class=c>");
            for (int i = 0; i < 17; i++)
            {
                html.Append("<div>item ").Append(i).Append("</div>");
            }

            html.Append("</div>");
        }

        var md = MutableDocument.Parse(html.ToString());
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = W, ViewportHeight = H });
        var random = new Random(seed);
        int alone = 0;
        for (int step = 0; step < 60; step++)
        {
            string n = random.Next(4).ToString(CultureInfo.InvariantCulture);
            string words = string.Join(' ', Enumerable.Repeat("word", random.Next(1, 40)));
            int before = Alone(p);
            switch (random.Next(3))
            {
                case 0:
                    md.Root.GetElementById("b" + n).SetTextContent(words);
                    break;
                case 1:
                    md.Root.GetElementById("p" + n).SetTextContent(words);
                    break;
                default:
                    md.Root.GetElementById("b" + n).SetAttribute("style", "height:" + random.Next(0, 90).ToString(CultureInfo.InvariantCulture) + "px");
                    break;
            }

            p.Flush();
            alone += Alone(p) > before ? 1 : 0;

            HtmlPage hp = p.Page;
            var fresh = new FragmentTree(hp.Boxes);
            new BlockLayoutEngine().Layout(hp.Boxes, new LayoutInput(W, H, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars }, fresh);
            string? difference = fresh.FirstDifferenceByWalk(hp.Fragments);
            Assert.True(difference is null, "step " + step + ": " + difference);
        }

        Assert.True(alone > 20, "laid out alone " + alone + " times");
    }
}
