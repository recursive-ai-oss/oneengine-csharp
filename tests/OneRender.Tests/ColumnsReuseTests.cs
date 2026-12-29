using System.Globalization;
using System.Linq;
using System.Text;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static OneRender.Tests.StructuralEditEqualityTests;

namespace OneRender.Tests;

/// <summary>A multi-column container that did not change is taken from the layout before, cut as it was, and the page comes out as a build of the same document makes it.</summary>
[Collection("ContainedLayoutSwitch")]
public class ColumnsReuseTests
{
    private static string Page()
    {
        var html = new StringBuilder("<!DOCTYPE html><style>body{margin:0;font:14px/18px Liberation Sans}p{margin:4px 0}.f{float:right;width:120px}"
            + ".c{column-width:150px;column-rule:1px solid;margin:6px 0}.two{column-count:2}.h{height:90px}.b{border:3px solid;padding:5px}"
            + "ol{margin:4px 0}</style><body><div id=f class=f style='height:200px'>float</div>");
        for (int i = 0; i < 8; i++)
        {
            html.Append(CultureInfo.InvariantCulture, $"<div><p id=p{i}>paragraph {i} with words enough to run over a line or two beside whatever floats here, and then some more of them</p>");
            if (i % 3 == 1)
            {
                html.Append(CultureInfo.InvariantCulture, $"<div id=c{i} class=c><ol>");
                for (int k = 0; k < 9; k++)
                {
                    html.Append(CultureInfo.InvariantCulture, $"<li id=l{i}_{k}>entry {k} of the list, <a href=x>a link</a> and {new string('a', (k % 4) + 1)} few more words</li>");
                }

                html.Append("</ol></div>");
            }

            html.Append("</div>");
        }

        return html.ToString();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void RandomEditsAroundColumnsEqualAFreshPage(int seed)
    {
        var md = MutableDocument.Parse(Page());
        InteractivePage p = InteractivePage.Create(md, Options());
        var random = new Random(seed);
        for (int step = 0; step < 60; step++)
        {
            int what = random.Next(5);
            MutableNode para = Find(md, "p" + random.Next(8).ToString(CultureInfo.InvariantCulture));
            MutableNode columns = Find(md, "c" + (1 + (3 * random.Next(3))).ToString(CultureInfo.InvariantCulture));
            switch (what)
            {
                case 0:
                    para.SetTextContent(string.Join(' ', Enumerable.Repeat("word", random.Next(1, 90))));
                    break;
                case 1:
                    Find(md, "f").SetAttribute("style", "height:" + random.Next(1, 500).ToString(CultureInfo.InvariantCulture) + ".04px");
                    break;
                case 2:
                    columns.SetAttribute("class", random.Next(5) switch { 0 => "c two", 1 => "c h", 2 => "c b", 3 => "", _ => "c" });
                    break;
                case 3:
                    Find(md, "l" + (1 + (3 * random.Next(3))).ToString(CultureInfo.InvariantCulture) + "_" + random.Next(9).ToString(CultureInfo.InvariantCulture))
                        .SetTextContent(string.Join(' ', Enumerable.Repeat("item", random.Next(1, 30))));
                    break;
                default:
                    para.SetAttribute("style", "margin:" + random.Next(0, 30).ToString(CultureInfo.InvariantCulture) + "px 0");
                    break;
            }

            AssertSameAsFresh(p, md, "seed " + seed + " step " + step + " " + what);
        }
    }

    [Fact]
    public void UnchangedColumnsAndParagraphsBesideAFloatAreReused()
    {
        var md = MutableDocument.Parse(Page());
        InteractivePage p = InteractivePage.Create(md, Options());
        Find(md, "p0").SetTextContent("short");
        AssertSameAsFresh(p, md, "text");
        Assert.True(p.Page.Updater!.ReusedSubtrees >= 8, "reused " + p.Page.Updater.ReusedSubtrees);
    }
}
