using System.Globalization;
using System.Linq;
using System.Text;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static OneRender.Tests.StructuralEditEqualityTests;

namespace OneRender.Tests;

/// <summary>Paragraphs below or beside unchanged floats are taken from the layout before, and the page comes out as a build of the same document makes it.</summary>
[Collection("ContainedLayoutSwitch")]
public class FloatsAboveReuseTests
{
    private static string Page()
    {
        var html = new StringBuilder("<!DOCTYPE html><style>body{margin:0;font:14px/18px Liberation Sans}p{margin:4px 0}.l{float:left;width:90px;margin-right:6px}"
            + ".r{float:right;width:120px}.fc{display:flow-root}.neg{margin-top:-30px}.pad{padding-top:7px}</style><body>");
        for (int i = 0; i < 24; i++)
        {
            if (i % 6 == 0)
            {
                html.Append(CultureInfo.InvariantCulture, $"<div id=f{i} class={(i % 12 == 0 ? "l" : "r")} style='height:{30 + i}px'>float {i}</div>");
            }

            html.Append(CultureInfo.InvariantCulture, $"<div><p id=p{i}>paragraph {i} with words enough to run over a line or two beside whatever floats here, and then some more of them</p></div>");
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
    public void RandomEditsBesideAndBelowFloatsEqualAFreshPage(int seed)
    {
        var md = MutableDocument.Parse(Page());
        InteractivePage p = InteractivePage.Create(md, Options());
        var random = new Random(seed);
        for (int step = 0; step < 60; step++)
        {
            int what = random.Next(5);
            MutableNode para = Find(md, "p" + random.Next(24).ToString(CultureInfo.InvariantCulture));
            MutableNode floated = Find(md, "f" + (6 * random.Next(4)).ToString(CultureInfo.InvariantCulture));
            switch (what)
            {
                case 0:
                    para.SetTextContent(string.Join(' ', Enumerable.Repeat("word", random.Next(1, 90))));
                    break;
                case 1:
                    floated.SetAttribute("style", "height:" + random.Next(1, 220).ToString(CultureInfo.InvariantCulture) + ".04px");
                    break;
                case 2:
                    para.SetAttribute("class", random.Next(4) switch { 0 => "fc", 1 => "neg", 2 => "pad", _ => "" });
                    break;
                case 3:
                    floated.SetAttribute("class", random.Next(3) switch { 0 => "l", 1 => "r", _ => "" });
                    break;
                default:
                    para.SetAttribute("style", "clear:" + (random.Next(2) == 0 ? "both" : "none"));
                    break;
            }

            AssertSameAsFresh(p, md, "seed " + seed + " step " + step + " " + what);
        }
    }

    [Fact]
    public void ParagraphsBelowTheFloatsAreReused()
    {
        var md = MutableDocument.Parse(Page());
        InteractivePage p = InteractivePage.Create(md, Options());
        Find(md, "f0").SetAttribute("style", "height:30.04px");
        AssertSameAsFresh(p, md, "float");
        Assert.True(p.Page.Updater!.ReusedSubtrees >= 8, "reused " + p.Page.Updater.ReusedSubtrees);
    }

    [Fact]
    public void ParagraphsBesideAnUnchangedFloatAreReused()
    {
        var md = MutableDocument.Parse(Page());
        InteractivePage p = InteractivePage.Create(md, Options());
        Find(md, "f18").SetAttribute("style", "height:47px");
        AssertSameAsFresh(p, md, "last float");
        Assert.True(p.Page.Updater!.ReusedSubtrees >= 18, "reused " + p.Page.Updater.ReusedSubtrees);
    }
}
