using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A page's version that takes over the slot data of the one before holds what a whole build of that data holds.</summary>
public class PageVersionShadowTests
{
    private const string Page =
        "<!doctype html><body><div id=h1><template shadowrootmode=open><p><slot name=a></slot></p><slot><i>fallback</i></slot>" +
        "<div id=h2><template shadowrootmode=open><slot part=s></slot></template><u>in</u></div></template><b slot=a>one</b>two</div>" +
        "<section id=out><p>plain</p><p>more</p></section></body>";

    private static List<string> Lines(Document d, ShadowData shadow)
    {
        var lines = new List<string>
        {
            "hosts " + string.Join(",", shadow.Hosts.Order()),
            "slots " + string.Join(",", shadow.Slots.Order()),
            "parts " + string.Join(",", shadow.PartElements.Order()),
        };
        for (int i = 0; i < d.NodeCount; i++)
        {
            lines.Add($"{i}: {shadow.AssignedSlot(i)} {shadow.IsActiveSlot(i)} {shadow.FlatParent(d.Arena, i)} {shadow.FlatFirstChild(d.Arena, i)} {shadow.FlatNextSibling(d.Arena, i)}");
        }

        return lines;
    }

    private static List<MutableNode> Nodes(MutableNode root)
    {
        var all = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(root);
        while (stack.TryPop(out MutableNode n))
        {
            all.Add(n);
            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push(c);
            }

            if (n.Kind == NodeKind.Element && n.ShadowRoot is { IsNull: false } shadow)
            {
                stack.Push(shadow);
            }
        }

        return all;
    }

    private static void Step(MutableDocument d, MutableNode body, Random random)
    {
        List<MutableNode> nodes = Nodes(body);
        List<MutableNode> elements = nodes.Where(n => n.Kind == NodeKind.Element && n.LocalName != "body").ToList();
        List<MutableNode> parents = nodes.Where(n => n.Kind is NodeKind.Element or NodeKind.ShadowRoot).ToList();
        T Pick<T>(List<T> list) => list[random.Next(list.Count)];
        if (elements.Count < 4)
        {
            body.SetInnerHtml("<div><p></p>t</div><span>s</span><slot></slot><b part=p>b</b>");
            body.FirstChild.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<p><slot name=a></slot></p><slot></slot>");
            return;
        }

        MutableNode element = Pick(elements);
        switch (random.Next(12))
        {
            case 0:
            case 1:
            case 2:
                // Text put in the place of text: what a page does on most keys.
                if (element.FirstChild is { IsNull: false, Kind: NodeKind.Text } text && text.NextSibling.IsNull)
                {
                    element.RemoveChild(text);
                    d.Release(text);
                    element.AppendChild(d.CreateTextNode("t" + random.Next(100)));
                }

                break;
            case 3:
                Pick(parents).AppendChild(d.CreateElement(Pick(["span", "slot", "div"])));
                break;
            case 4:
                element.Remove();
                if (random.Next(2) == 0)
                {
                    d.Release(element);
                }

                break;
            case 5:
                MutableNode to = Pick(parents);
                if (!Nodes(element).Contains(to))
                {
                    to.AppendChild(element);
                }

                break;
            case 6:
                element.SetAttribute("slot", Pick(["a", "b", ""]));
                break;
            case 7:
                element.SetAttribute(Pick(["name", "part", "class"]), Pick(["a", "b"]));
                break;
            case 8:
                element.RemoveAttribute(Pick(["slot", "name", "part"]));
                break;
            case 9:
                if (element.LocalName == "div" && element.ShadowRoot.IsNull)
                {
                    element.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<slot></slot><em part=e>e</em>");
                }

                break;
            case 10:
                Pick(parents).AppendChild(d.CreateTextNode("x"));
                break;
            default:
                element.SetAttribute("data-n", random.Next(9).ToString());
                break;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Carried_slot_data_equals_a_whole_build(int seed)
    {
        MutableDocument d = MutableDocument.Parse(Page);
        var random = new Random(seed);
        MutableNode body = d.GetElementById("h1").Parent;
        WorkingSnapshot? previous = null;
        SlotColumns? spare = null;
        int carried = 0;
        for (int commit = 0; commit < 300; commit++)
        {
            Step(d, body, random);
            d.Commit();
            WorkingSnapshot version = d.PageVersion(spare, previous, default);
            if (ReferenceEquals(version, previous))
            {
                continue;
            }

            Document document = version.Document;
            ShadowData held = document.Shadow;
            Assert.Equal(Lines(document, ShadowData.Build(document)), Lines(document, held));
            if (previous is not null)
            {
                carried += held.SharesTreesWith(previous.Document.Shadow) ? 1 : 0;
                spare = previous.Retire();
            }

            previous = version;
        }

        Assert.True(carried > 50, carried.ToString());
    }
}
