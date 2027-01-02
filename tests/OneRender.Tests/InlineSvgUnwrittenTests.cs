using System;
using System.Collections.Generic;
using System.Globalization;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A restyled drawing is written when it is first read, not by each flush: whatever reads it finds what a page built from the same document has.
/// </summary>
[Collection("ContainedLayoutSwitch")]
public class InlineSvgUnwrittenTests
{
    private const string Html =
        "<!DOCTYPE html><html><head><style>html,body{margin:0}.a{fill:red}.b{fill:#00f;stroke:#000}.thick rect{stroke-width:3px}" +
        "#box{color:green}#box.ink{color:purple}svg:hover .a{fill:orange}</style></head><body><div id=box>" +
        "<svg id=s width=200 height=100><defs><clipPath id=clip><rect id=cr width=40 height=40 /></clipPath></defs><g id=g clip-path=url(#clip)><rect id=r0 class=a x=0 y=0 width=20 height=20 /><rect id=r1 class=b x=30 y=0 width=20 height=20 />" +
        "<circle id=c cx=80 cy=20 r=10 fill=currentColor /><text id=t x=0 y=60>text</text></g></svg></div><div style=\"width:50px;height:20px;background:#333;clip-path:url(#clip)\"></div><p id=after>after</p>";

    private static void Change(Random random, MutableDocument md, ref int made)
    {
        MutableNode g = md.GetElementById("g");
        List<MutableNode> shapes = g.QuerySelectorAll("*");
        MutableNode shape = shapes.Count > 0 ? shapes[random.Next(shapes.Count)] : default;
        string number = random.Next(0, 60).ToString(CultureInfo.InvariantCulture);
        switch (random.Next(9))
        {
            case 0 when !shape.IsNull:
                shape.SetAttribute(random.Next(2) == 0 ? "x" : "y", number);
                break;
            case 1 when !shape.IsNull:
                shape.SetAttribute("class", random.Next(2) == 0 ? "a" : "b");
                break;
            case 2:
                MutableNode rect = md.CreateElement("rect", RecursiveAI.OneHtml.ElementNamespace.Svg);
                rect.SetAttribute("id", "n" + made++);
                rect.SetAttribute("x", number);
                rect.SetAttribute("y", "30");
                rect.SetAttribute("width", "15");
                rect.SetAttribute("height", "15");
                g.AppendChild(rect);
                break;
            case 3 when !shape.IsNull:
                shape.Remove();
                break;
            case 4:
                md.GetElementById("box").SetAttribute("class", random.Next(2) == 0 ? "ink" : "");
                break;
            case 5:
                md.GetElementById("s").SetAttribute("class", random.Next(2) == 0 ? "thick" : "");
                break;
            case 6 when !shape.IsNull:
                shape.SetAttribute("fill", random.Next(2) == 0 ? "teal" : "currentColor");
                break;
            case 7:
                md.GetElementById("cr").SetAttribute("width", number);
                break;
            default:
                md.GetElementById("after").SetAttribute("title", number);
                if (!md.GetElementById("t").IsNull)
                {
                    md.GetElementById("t").SetAttribute("x", number);
                }
                break;
        }
    }

    [Fact]
    public void FlushesBetweenPaintsLeaveTheDrawingToBeWrittenOnce()
    {
        int waited = 0;
        for (int seed = 0; seed < 25; seed++)
        {
            var random = new Random(seed);
            MutableDocument md = MutableDocument.Parse(Html);
            InteractivePage p = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
            p.Flush();
            int made = 0;
            for (int step = 0; step < 6; step++)
            {
                for (int edits = random.Next(1, 5); edits > 0; edits--)
                {
                    Change(random, md, ref made);
                    p.Flush();
                    waited += p.Page.Styled.UnwrittenDrawings;
                }

                StructuralEditEqualityTests.AssertSameAsFresh(p, md, "seed " + seed + " step " + step);
                Assert.Equal(0, p.Page.Styled.UnwrittenDrawings);
            }
        }

        Assert.True(waited > 100, "flushes that left a drawing: " + waited);
    }
}
