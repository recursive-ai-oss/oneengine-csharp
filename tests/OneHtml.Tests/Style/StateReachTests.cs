using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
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
}
