using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A change of hover compares the <c>:host</c>, <c>::slotted()</c> and <c>::part()</c> rules of the elements a rule can read it from,
/// and every style equals a fresh one (CSS Scoping 1, CSS Shadow Parts 1).
/// </summary>
public class ScopedHoverReachTests
{
    private const int Count = 100;

    [Theory]
    // The rules that read another element than the styled one name it: only what it holds is compared.
    [InlineData(".row:hover x-c::part(t){color:red}", "", true)]
    [InlineData("x-c:has(> .btn:hover)::part(t){color:red}", "", true)]
    [InlineData("#l .row:not(:hover) x-c::part(t){color:red}", "", true)]
    [InlineData(".row:hover + .row x-c::part(t){color:red}", "", true)]
    [InlineData("", ":host(.card:hover) ::slotted(b){color:red}", true)]
    [InlineData("x-c::part(t):hover{color:red}", ":host(:hover){color:blue}", true)]
    [InlineData(":is(.row:hover, .none) x-c::part(t){color:red}", "", true)]
    // Rules that do not.
    [InlineData("div:has(> :hover) x-c::part(t){color:red}", "", false)]
    [InlineData("", ":host(:hover) ::slotted(b){color:red}", false)]
    public void HoverEqualsFreshStylesAndComparesWhatItReaches(string rules, string inner, bool keyed)
    {
        string component = "<div class=row><x-c class=card><template shadowrootmode=open><style>" + inner
            + "</style><i part=t>t</i><slot></slot></template><b>b</b></x-c><button class=btn>x</button></div>";
        Document doc = Document.Parse("<!DOCTYPE html><style>" + rules + "</style><body><div id=l>"
            + string.Concat(Enumerable.Repeat(component, Count)) + "</div>");
        DocumentStyles start = DocumentStyles.Create(doc);
        start.ComputeAll();
        LiveDocumentStyles live = LiveDocumentStyles.Create(start);
        Node[] all = [.. Every(doc.DocumentElement)];
        Node[] targets = [.. "b i button x-c div".Split().SelectMany(n => all.Where(e => e.LocalName == n).Take(3))];
        int most = 0;
        foreach (Node target in targets)
        {
            int before = RestyleWork.Compared;
            live.ApplyState(ElementStateChange.Hover(target));
            most = System.Math.Max(most, RestyleWork.Compared - before);
            DocumentStyles fresh = DocumentStyles.Create(doc, live.GetContext());
            foreach (Node e in all)
            {
                Assert.Null(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }
        }

        // The list itself is on every chain: the first move into it may look once at each component, a move inside it at a few.
        live.ApplyState(ElementStateChange.Hover(targets[0]));
        int from = RestyleWork.Compared;
        live.ApplyState(ElementStateChange.Hover(targets[3]));
        if (keyed)
        {
            Assert.InRange(RestyleWork.Compared - from, 0, 20);
        }
    }

    private static System.Collections.Generic.IEnumerable<Node> Every(Node node)
    {
        yield return node;
        if (!node.ShadowRoot.IsNull)
        {
            for (Node c = node.ShadowRoot.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.IsElement)
                {
                    foreach (Node e in Every(c))
                    {
                        yield return e;
                    }
                }
            }
        }

        for (Node c = node.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.IsElement)
            {
                foreach (Node e in Every(c))
                {
                    yield return e;
                }
            }
        }
    }
}
