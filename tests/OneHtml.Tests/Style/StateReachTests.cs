using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A change of state restyles what the rules say it reaches, however large the page.</summary>
public class StateReachTests
{
    [Theory]
    [InlineData(".row:hover{color:red}")]
    [InlineData(".row:hover span{color:red}")]
    [InlineData(":is(.row:hover span){color:red}")]
    [InlineData("span:is(:where(.row):hover *){color:red}")]
    [InlineData(".row:has(span:hover){color:red}")]
    public void HoverOnALargePageRestylesAFewElements(string css)
    {
        const int Rows = 3000;
        string rows = string.Concat(Enumerable.Range(0, Rows).Select(i => $"<div class=row id=r{i}><span id=s{i}>x</span></div>"));
        Document document = Document.Parse($"<!doctype html><style>{css} span::after{{content:'a'}} .row:hover::before{{content:'b'}}</style>{rows}");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        live.ApplyState(ElementStateChange.Hover(document.GetElementById("s10")));
        RestyleWork.Cascaded = 0;

        live.ApplyState(ElementStateChange.Hover(document.GetElementById("s2000")));

        Assert.InRange(RestyleWork.Cascaded, 2, 4);
        Assert.InRange(live.ChangedElementIndices.Length, 2, 4);
        Assert.True(live.TryGetPseudoElementReach(out ReadOnlySpan<int> reach));
        Assert.Equal(
            new[] { document.GetElementById("r10").Index, document.GetElementById("r2000").Index },
            reach.ToArray().Order());
    }

    // Each selector with state in an argument: the elements the state did not move to or from are found through anchors of their own.
    [Theory]
    [InlineData(":is(.a:hover .b){color:red}")]
    [InlineData(":is(.a:hover > .b) .c{color:red}")]
    [InlineData(".c:not(.a:hover *){color:red}")]
    [InlineData(":is(.a:hover ~ .b) .c{color:red}")]
    [InlineData(":is(.a:hover + .b){color:red}")]
    [InlineData(":is(:is(.a:hover .b) .c) + .d{color:red}")]
    [InlineData(":where(.a:hover .b, .d:hover ~ .c){color:red}")]
    [InlineData(".a:hover .b { & .c {color:red} }")]
    [InlineData(".b:nth-child(2 of :not(:hover)){color:red}")]
    public void StateInAnArgumentEqualsAFreshCascade(string css)
    {
        const string Body = "<div class=a><div class=b><i class=c>1</i></div><div class=b><i class=c>2</i><i class=d>3</i></div><p class=c>4</p></div>"
            + "<div class=b><i class=c>5</i></div><i class=d>6</i><div class=a><p class=d>7</p><p class=b>8</p><p class=c>9</p><p class=b>10</p></div>";
        Document document = Document.Parse($"<!doctype html><style>{css}</style>{Body}");
        DocumentStyles styles = DocumentStyles.Create(document);
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Node[] elements = DocumentStyles.AllElements(document).ToArray();
        var rng = new Random(1);
        for (int step = 0; step < 200; step++)
        {
            live.ApplyState(ElementStateChange.Hover(elements[rng.Next(elements.Length)]));
            DocumentStyles fresh = DocumentStyles.Create(document, live.GetContext());
            foreach (Node e in elements)
            {
                Assert.True(
                    live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null,
                    $"step {step}: {e.LocalName}.{e.GetAttribute("class")} #{e.Index}");
            }
        }
    }

    // One walk serves every changed selector, and asks an element only about those whose subject it could be: by id, class, type
    // (as written for foreign elements) or anything, at each depth a selector leads to, across shadow trees and in quirks mode.
    [Theory]
    [InlineData("<!doctype html>")]
    [InlineData("")]
    public void ManySelectorsOverOneWalkEqualAFreshCascade(string doctype)
    {
        const string Css = """
            div:hover > i{color:red} div:hover i{margin-left:1px} .a:hover > * > .c{margin-top:1px} .a:hover #u{margin-right:1px}
            div:hover foreignObject{margin-bottom:1px} section:hover [data-x]{padding-left:1px} .a:hover .C{padding-top:1px}
            .a:hover::after{content:'x'} .a:hover + .b i{width:1px} .a:hover ~ i{height:1px} div:hover .c.d::before{content:'y'}
            .a:hover{--x:1} i{--y:0} .c::after{content:'z'} .c:hover::after{color:red} div:hover > .c::after{width:1px}
            @container style(--x: 1) { .c.d > *::before, i.c::before { content:'q' } }
            """;
        const string Body = "<div class=a><div class='x c d'><i class=c id=u>1</i><svg><foreignObject><i class=c>2</i></foreignObject></svg></div></div>"
            + "<div class=b><i data-x class=C>3</i></div><i>4</i>"
            + "<section><div id=host class=a><template shadowrootmode=open><style>div:hover ::slotted(.s){color:blue} .w:hover::part(q){color:red}"
            + " .w:hover slot.z::slotted(*){margin-left:2px} :host(:hover) .in{color:green}"
            + " ::slotted(:hover){margin-top:3px} :host(:hover)::before{content:'h'} ::slotted(.s:hover)::before{content:'s'} :host(:focus-within)::after{content:'f'}"
            + " .w:hover::part(q)::before{content:'p'} :host:has(.in:hover) slot{color:red} ::part(q):hover{color:navy} .in:hover ~ x-q::part(q){color:teal}</style>"
            + "<div class=w><slot class=z></slot><b class=in>5</b><x-q><template shadowrootmode=open><em part=q>7</em></template></x-q></div></template>"
            + "<span class=s data-x>6</span></div></section>";
        MutableDocument mutable = MutableDocument.Parse($"{doctype}<style>{Css}</style><body>{Body}");
        Document document = mutable.Commit().Snapshot.Document;
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        Node[] elements = DocumentStyles.AllElements(document).ToArray();
        var rng = new Random(1);
        for (int step = 0; step < 200; step++)
        {
            live.ApplyState(ElementStateChange.Hover(elements[rng.Next(elements.Length)]));
            DocumentStyles fresh = DocumentStyles.Create(document, live.GetContext());
            foreach (Node e in elements)
            {
                Assert.True(
                    live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null,
                    $"step {step}: {e.LocalName}.{e.GetAttribute("class")} #{e.Index}");
                Assert.Equal(fresh.HasGeneratedContent(e, PseudoElementKind.After), live.HasGeneratedContent(e, PseudoElementKind.After));
                Assert.Equal(fresh.HasGeneratedContent(e, PseudoElementKind.Before), live.HasGeneratedContent(e, PseudoElementKind.Before));
                foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After })
                {
                    ComputedStyle? held = live.GetPseudoStyle(e, kind), made = fresh.GetPseudoStyle(e, kind);
                    Assert.True(
                        held is null ? made is null : made is not null && held.FirstComputedDifference(made) is null,
                        $"step {step}: {e.LocalName}.{e.GetAttribute("class")}::{kind}");
                }
            }
        }
    }

    // In a shadow tree a pseudo-element's rules read more than the element's own style, so its cached answer is dated: a state that
    // does not reach the element leaves it good.
    [Fact]
    public void HoverElsewhereLeavesPseudoStylesInAShadowTreeCached()
    {
        MutableDocument mutable = MutableDocument.Parse(
            "<!doctype html><div id=h><template shadowrootmode=open><style>i::before{content:'a'} p:hover{color:red}</style><i></i><p>x</p></template></div>");
        Document document = mutable.Commit().Snapshot.Document;
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        ShadowRootRead(document, out Node i, out Node p);
        Assert.NotNull(live.GetPseudoStyle(i, PseudoElementKind.Before));
        live.ApplyState(ElementStateChange.Hover(p));
        RestyleWork.PseudoMatched = 0;

        Assert.NotNull(live.GetPseudoStyle(i, PseudoElementKind.Before));

        Assert.Equal(0, RestyleWork.PseudoMatched);
    }

    private static void ShadowRootRead(Document document, out Node i, out Node p)
    {
        Node root = document.GetElementById("h").ShadowRoot;
        i = root.QuerySelector("i");
        p = root.QuerySelector("p");
    }

    [Fact]
    public void HoverInAPageOfShadowHostsComparesOnlyTheHostsItReaches()
    {
        const int Hosts = 500;
        string hosts = string.Concat(Enumerable.Range(0, Hosts).Select(n =>
            $"<div id=h{n}><template shadowrootmode=open><style>:host(:hover) i{{color:red}} ::slotted(:hover){{color:blue}}</style><i></i><slot></slot></template><span id=s{n}>x</span></div>"));
        Document document = MutableDocument.Parse("<!doctype html><body>" + hosts).Commit().Snapshot.Document;
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(document));
        live.ApplyState(ElementStateChange.Hover(document.GetElementById("s10")));
        RestyleWork.Compared = 0;

        live.ApplyState(ElementStateChange.Hover(document.GetElementById("s400")));

        Assert.InRange(RestyleWork.Compared, 1, 8);
        DocumentStyles fresh = DocumentStyles.Create(document, live.GetContext());
        foreach (Node e in DocumentStyles.AllElements(document))
        {
            Assert.Null(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
        }
    }
}
