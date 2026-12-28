using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>The engine restyles a page's snapshots as a fresh cascade would, and lists what differs.</summary>
public sealed class CascadeSnapshotTests
{
    private const string Body =
        "<body><div id=e0><div id=e1><p id=e2>1</p><p id=e3><span>2</span></p></div><div id=e4><span id=e5>3</span></div></div><div id=e6></div><p id=e7>4</p>";

    // No rule reads a place among siblings, so more of the attribute changes reach one element.
    private const string Plain =
        "<!doctype html><style>div > p::after{content:'a'}[data-x] p{word-spacing:1px}div:not(.c) > span{text-transform:uppercase}" +
        ".b{--w:3px;color:green}p{text-indent:var(--w, 1px)}.c::before{content:'c';color:inherit}:is(.d, [data-x]) > span::before{content:'x'}" +
        "[dir=rtl] > span{font-weight:bold}p:empty{visibility:hidden}.a{font-size:20px}</style>" + Body;

    // Sibling and structural rules.
    private const string Page =
        "<!doctype html><style>p:first-child{color:red}p:last-child{letter-spacing:9px}p:nth-child(2) span{text-indent:3px}.a ~ div{white-space-collapse:preserve}" +
        "p:empty{visibility:hidden}.b > p::after{content:'a'}[data-x] p{word-spacing:1px}div:not(.c) > span{text-transform:uppercase}.a + p{font-size:20px}" +
        ".b{--w:3px;color:green}p{text-indent:var(--w, 1px)}.c::before{content:'c';color:inherit}#e1 p + p{color:blue}:is(.d, [data-x]) span::before{content:'x'}" +
        "[dir=rtl] span{font-weight:bold}p:empty + p{font-size:12px}div:nth-last-of-type(2) p{font-style:italic}</style>" + Body;

    private static MutableNode Id(MutableDocument doc, string id) => doc.DocumentElement.GetElementById(id);

    private const string Has = "<style>div:has(.a) > p{color:olive}p:has(+ .b){letter-spacing:2px}#e0:has([data-x]) span{text-indent:7px}</style>";

    // A shadow tree with a slot, on the host the changes go to.
    private const string Shadow =
        "<div id=h><template shadowrootmode=open><style>:host(.a){color:teal}:host([data-x]) p{color:navy}::slotted(.b){color:maroon}p:first-child{text-indent:5px}" +
        ".c span{letter-spacing:4px}</style><div><p>s</p><slot></slot></div></template><p id=h1 class=b><span>k</span></p><p id=h2>m</p></div>";

    [Theory]
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(3, "")]
    [InlineData(4, Has)]
    [InlineData(5, Has)]
    [InlineData(6, Has)]
    [InlineData(7, Shadow)]
    [InlineData(8, Shadow)]
    [InlineData(9, Shadow)]
    [InlineData(10, null)]
    [InlineData(11, null)]
    [InlineData(12, null)]
    public void Random_changes_equal_a_fresh_cascade_and_are_listed(int seed, string? more)
    {
        MutableDocument doc = MutableDocument.Parse(more is null ? Plain : Page + more);
        using var engine = CascadeStyleEngine.ForSnapshots(doc);
        WorkingSnapshot from = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(from.Document);
        styles.ComputeAll();
        var rng = new Random(seed);
        string[] classes = ["", "a", "b", "c", "d", "a b", "b c"];
        for (int step = 0; step < 150; step++)
        {
            string[] ids = more == Shadow ? ["e0", "e1", "e4", "h", "h1", "h2"] : ["e0", "e1", "e2", "e3", "e4", "e5", "e6", "e7"];
            MutableNode node = Id(doc, ids[rng.Next(ids.Length)]);
            if (node.IsNull)
            {
                continue;
            }

            switch (rng.Next(9))
            {
                case 0:
                case 1:
                    node.SetAttribute("class", classes[rng.Next(classes.Length)]);
                    break;
                case 2:
                    if (rng.Next(2) == 0)
                    {
                        node.SetAttribute("data-x", "1");
                    }
                    else
                    {
                        node.RemoveAttribute("data-x");
                    }

                    break;
                case 3:
                    node.SetAttribute("dir", rng.Next(2) == 0 ? "rtl" : "ltr");
                    break;
                case 4:
                    MutableNode added = doc.CreateElement(rng.Next(2) == 0 ? "p" : "span");
                    added.AppendChild(doc.CreateTextNode("n"));
                    node.InsertBefore(added, rng.Next(2) == 0 ? node.FirstChild : default);
                    break;
                case 5:
                    if (node.LastChild is { IsNull: false } last)
                    {
                        last.Remove();
                    }

                    break;
                case 6:
                    node.SetInnerHtml(rng.Next(2) == 0 ? string.Empty : "t");
                    break;
                default:
                    MutableNode other = Id(doc, ids[rng.Next(ids.Length)]);
                    bool inside = false;
                    for (MutableNode at = node; !at.IsNull; at = at.Parent)
                    {
                        inside |= at == other;
                    }

                    if (!other.IsNull && !inside)
                    {
                        node.InsertBefore(other, node.FirstChild);
                    }

                    break;
            }

            doc.Commit();
            WorkingSnapshot to = doc.Snapshot();
            if (to.Version == from.Version)
            {
                continue;
            }

            RestyleResult result = engine.RestyleSnapshot(styles, doc.ChangesSince(from), from, to, default);

            AssertEqualsFresh(result, to.Document, $"seed {seed} step {step}");
            AssertListed(styles, result, from, to, $"seed {seed} step {step}");
            (from, styles) = (to, result.Styles);
        }
    }

    [Fact]
    public void A_change_that_reaches_one_element_is_derived_by_the_engine()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>.a{color:red}p:first-child{color:blue}</style><body><p id=p>1</p><p id=q>2</p>");
        using var engine = CascadeStyleEngine.ForSnapshots(doc);
        // The parser's own tree numbers its nodes otherwise than the snapshots built from the store, so start from one of those.
        Id(doc, "p").SetAttribute("data-x", "1");
        doc.Commit();
        WorkingSnapshot from = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(from.Document);
        styles.ComputeAll();

        Id(doc, "q").SetAttribute("class", "a");
        doc.Commit();
        WorkingSnapshot to = doc.Snapshot();
        RestyleResult result = engine.RestyleSnapshot(styles, doc.ChangesSince(from), from, to, default);

        Assert.Equal(1, engine.SnapshotRestyles);
        Assert.Single(result.RestyledElements);
        AssertEqualsFresh(result, to.Document, "class");
    }

    private static void AssertEqualsFresh(RestyleResult result, Document document, string where)
    {
        DocumentStyles fresh = DocumentStyles.Create(document);
        foreach (Node e in document.Root.DescendantElements)
        {
            Assert.True(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, $"{where}: <{e.LocalName}> #{e.GetAttribute("id")}");
            foreach (PseudoElementKind kind in (PseudoElementKind[])[PseudoElementKind.Before, PseudoElementKind.After])
            {
                Assert.True(Same(result.Styles.GetPseudoStyle(e, kind), fresh.GetPseudoStyle(e, kind)), $"{where}: <{e.LocalName}> #{e.GetAttribute("id")}::{kind}");
            }
        }
    }

    // What a renderer looks at again: an element of the old tree whose styles differ is in the lists.
    private static void AssertListed(DocumentStyles old, RestyleResult result, WorkingSnapshot from, WorkingSnapshot to, string where)
    {
        if (result.FullRecompute)
        {
            return;
        }

        int[] map = from.MapTo(to);
        var restyled = result.RestyledElements.ToHashSet();
        var pseudo = (result.PseudoElementsMayDiffer ?? []).ToHashSet();
        for (int i = 0; i < map.Length; i++)
        {
            Node was = from.Document.GetNode(i);
            if (!was.IsElement || map[i] < 0)
            {
                continue;
            }

            Node now = to.Document.GetNode(map[i]);
            Assert.True(restyled.Contains(map[i]) || old.GetStyle(was).FirstComputedDifference(result.Styles.GetStyle(now)) is null, $"{where}: <{now.LocalName}> #{now.GetAttribute("id")} not listed");
            foreach (PseudoElementKind kind in (PseudoElementKind[])[PseudoElementKind.Before, PseudoElementKind.After])
            {
                Assert.True(pseudo.Contains(map[i]) || Same(old.GetPseudoStyle(was, kind), result.Styles.GetPseudoStyle(now, kind)), $"{where}: <{now.LocalName}> #{now.GetAttribute("id")}::{kind} not listed");
            }
        }
    }

    private static bool Same(ComputedStyle? a, ComputedStyle? b) => a is null || b is null ? a is null && b is null : a.FirstComputedDifference(b) is null;
}
