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

/// <summary>An out-of-flow box whose content and height change is laid out alone, and gives what a layout of the whole page gives.</summary>
[Collection("ContainedLayoutSwitch")]
public class PositionedStopTests
{
    private const int W = 600, H = 400;

    private const string Drop = "<div id=drop style='position:absolute;STYLE'><ul id=list><li>one</li></ul></div>";

    [Theory]
    [InlineData("<header style='position:relative'><input>", "left:0;width:300px", "</header>", 100, 30)]
    [InlineData("<header style='position:relative;height:30px'>", "left:4px;right:9px", "</header>", 100, 30)]
    [InlineData("", "top:40px;left:20px;width:200px", "", 100, 30)]
    [InlineData("", "top:40px;left:20px;width:200px", "", 1, 0)]
    [InlineData("<header style='position:relative'><input>", "width:50%", "</header>", 1, 0)]
    [InlineData("<div style='position:relative;height:900px'>", "bottom:8px;width:200px", "</div>", 100, 20)]
    [InlineData("<div style='position:relative;height:300px;overflow:auto'>", "top:0;width:200px", "</div>", 100, 0)]
    [InlineData("<div style='position:relative'><p>a</p>", "top:100%;width:200px;max-height:90px;overflow:hidden", "</div>", 100, 20)]
    [InlineData("<div style='position:relative'><div style='padding:3px'>", "width:240px;padding:4px;border:2px solid", "<p>after</p></div></div>", 100, 20)]
    [InlineData("", "position:fixed;top:10px;right:10px;width:180px", "", 100, 30)]
    public void RandomEditsEqualAFreshLayout(string open, string style, string close, int paragraphs, int atLeastAlone)
    {
        var html = new StringBuilder("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}li{position:relative}b{position:absolute;right:0;top:0}</style><body>")
            .Append(open).Append(Drop.Replace("STYLE", style, StringComparison.Ordinal)).Append(close);
        for (int i = 0; i < paragraphs; i++)
        {
            html.Append("<div><p>paragraph ").Append(i).Append("</p></div>");
        }

        for (int seed = 1; seed <= 3; seed++)
        {
            var md = MutableDocument.Parse(html.ToString());
            InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = W, ViewportHeight = H });
            var random = new Random(seed);
            int alone = 0;
            for (int step = 0; step < 50; step++)
            {
                MutableNode list = md.Root.GetElementById("list")!;
                int n = list.Children.Count();
                string words = string.Join(' ', Enumerable.Repeat("word", random.Next(1, step % 9 == 0 ? 200 : 9))) + step.ToString(CultureInfo.InvariantCulture);
                switch (n == 0 ? 0 : random.Next(n > 9 ? 2 : 4))
                {
                    case 0 or 3 when n <= 9:
                        var li = md.CreateElement("li");
                        li.SetTextContent(words);
                        if (random.Next(3) == 0)
                        {
                            var badge = md.CreateElement("b");
                            badge.SetTextContent("new");
                            li.AppendChild(badge);
                        }

                        list.AppendChild(li);
                        break;
                    case 1:
                        list.Children.ElementAt(random.Next(n)).Remove();
                        break;
                    default:
                        list.Children.ElementAt(random.Next(n)).SetTextContent(words);
                        break;
                }

                var u = p.Page.Updater!;
                int before = u.ContainedLayouts;
                p.Flush();
                alone += u.ContainedLayouts > before || u.LastStops > 0 ? 1 : 0;

                HtmlPage hp = p.Page;
                var fresh = new FragmentTree(hp.Boxes);
                new BlockLayoutEngine().Layout(hp.Boxes, new LayoutInput(W, H, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars }, fresh);
                string? difference = fresh.FirstDifferenceByWalk(hp.Fragments);
                Assert.True(difference is null, "seed " + seed + " step " + step + ": " + difference);
            }

            Assert.True(alone >= atLeastAlone, "seed " + seed + ": laid out alone " + alone + " times");
        }
    }

    // Typing in a search field: the field changes, then the list of suggestions beside it, turn by turn.
    [Fact]
    public void TheListStaysAloneWhileTheFieldBesideItChanges()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}</style><body><header style='display:flex'><form style='flex:1'>"
            + "<div style='position:relative;display:flex'><div style='width:200px;height:24px;overflow:hidden'><div id=field>a</div></div>"
            + "<div style='position:absolute;top:100%;left:0;width:300px;display:flex'><ul id=list><li>one</li></ul></div></div></form></header>"
            + string.Concat(Enumerable.Repeat("<div><p>paragraph</p></div>", 100)));
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = W, ViewportHeight = H });
        int alone = 0;
        for (int step = 0; step < 16; step++)
        {
            if (step % 2 == 0)
            {
                md.Root.GetElementById("field")!.SetTextContent("query " + step.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                var li = md.CreateElement("li");
                li.SetTextContent("suggestion " + step.ToString(CultureInfo.InvariantCulture));
                md.Root.GetElementById("list")!.AppendChild(li);
            }

            var u = p.Page.Updater!;
            int before = u.ContainedLayouts;
            p.Flush();
            alone += u.ContainedLayouts > before || u.LastStops > 0 ? 1 : 0;

            HtmlPage hp = p.Page;
            var fresh = new FragmentTree(hp.Boxes);
            new BlockLayoutEngine().Layout(hp.Boxes, new LayoutInput(W, H, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars }, fresh);
            string? difference = fresh.FirstDifferenceByWalk(hp.Fragments);
            Assert.True(difference is null, "step " + step + ": " + difference);
        }

        Assert.Equal(16, alone);
    }
}
