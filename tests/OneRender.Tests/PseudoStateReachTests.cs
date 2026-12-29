using System;
using System.Linq;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A change of state looks at the pseudo-element boxes of the elements the rules name, and the page equals one built again
/// (Selectors 4 sections 4.5 and 9).
/// </summary>
public class PseudoStateReachTests
{
    [Fact]
    public void HoverOverOneRowOfALargePageLooksAtThatRow()
    {
        string rows = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<li id=r{i}><span>row {i}</span></li>"));
        InteractivePage p = Ix.Page("<ul>" + rows + "</ul>", 400, 300,
            "ul{margin:0;padding:0;list-style:none}li{height:20px}li::before{content:'- '}li:hover::before{content:'+ '}li:hover span::after{content:'!'}");
        p.HandlePointer(Ix.Move(5, 5, 0));
        HtmlPage page = p.Page;
        page.PseudoElementsCompared = 0;

        p.HandlePointer(Ix.Move(5, 45, 1));

        // The page the boxes of the rows were made again in: the two rows and their spans at most.
        Assert.InRange(page.PseudoElementsCompared, 1, 4);
    }

    [Fact]
    public void AHoverThatNoPseudoElementRuleReadsLooksAtNothing()
    {
        InteractivePage p = Ix.Page("<div id=a>a</div><div id=b>b</div>", 400, 300, "div{height:20px}div::before{content:'-'}#none:hover::before{content:'+'}");
        p.HandlePointer(Ix.Move(5, 12, 0));
        HtmlPage page = p.Page;
        page.PseudoElementsCompared = 0;

        p.HandlePointer(Ix.Move(5, 32, 1));

        Assert.Same(page, p.Page);
        Assert.Equal(0, page.PseudoElementsCompared);
    }

    [Fact]
    public void AnElementRuleThatNeedsEveryElementLeavesThePseudoElementsNamed()
    {
        string rows = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<li id=r{i}><span>row {i}</span></li>"));
        InteractivePage p = Ix.Page("<ul>" + rows + "</ul>", 400, 300,
            "ul{margin:0;padding:0;list-style:none}li{height:20px}li:hover::before{content:'+ '}li:nth-child(2 of :not(:hover)){color:red}");
        p.HandlePointer(Ix.Move(5, 5, 0));
        HtmlPage page = p.Page;
        page.PseudoElementsCompared = 0;

        p.HandlePointer(Ix.Move(5, 45, 1));

        // The rows whose colour moves with the positions, not every element of the page.
        Assert.InRange(page.PseudoElementsCompared, 1, 10);
    }

    private const string Style =
        "div,p,label{height:14px;margin:0;padding:1px;font:10px/12px Liberation Sans}#list,#card{height:auto}" +
        "p::before{content:'.'}p:hover::before{content:'h'}p:hover+p::after{content:'n'}p:focus~p::before{content:'f'}" +
        "#list:has(p:hover) #mark::after{content:'has'}#card:has(input:checked)+#mark::before{content:'on'}" +
        ":is(.group:hover .in)::after{content:'g'}.group:not(:hover) .out::before{content:'o'}" +
        ".deep:is(.group:focus-within > div) p::after{content:'w'}:is(#a:hover ~ p)::after{content:'s'}" +
        "#card:hover{color:red}#card p::after{content:'c';color:inherit}input:focus::placeholder{color:red}" +
        "p:nth-child(2 of :not(:hover))::before{content:'2'}";

    private const string Body =
        "<div id=list><p id=a tabindex=0>a</p><p id=b tabindex=0>b</p><p id=c tabindex=0>c</p></div>" +
        "<div id=card class=group tabindex=0><div class=deep><p id=d class='in out'>d</p></div></div><div id=mark>m</div>" +
        "<input id=t placeholder=type><label for=t id=l>label</label>";

    [Theory]
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(3, "")]
    [InlineData(4, "p:nth-child")]
    [InlineData(5, "p:nth-child")]
    [InlineData(6, "p:nth-child")]
    public void RandomPointersEqualAPageBuiltAgain(int seed, string without)
    {
        // Without the :nth-child(of) rule the cascade names the elements; with it every element is looked at.
        string style = without.Length == 0 ? Style : Style[..Style.IndexOf(without, StringComparison.Ordinal)];
        InteractivePage p = Ix.Page(Body, 400, 300, style);
        InteractivePage q = Ix.Page(Body, 400, 300, style);
        q.DisableInPlaceRestyle = true;
        var rng = new Random(seed);
        for (int step = 0; step < 80; step++)
        {
            double x = rng.Next(2, 120), y = rng.Next(2, 130);
            int op = rng.Next(6);
            foreach (InteractivePage page in new[] { p, q })
            {
                page.HandlePointer(Ix.Move(x, y, step));
                if (op == 0)
                {
                    page.HandlePointer(Ix.Down(x, y, step));
                    page.HandlePointer(Ix.Up(x, y, step));
                }
            }

            Assert.True(Describe(q) == Describe(p), $"seed {seed} step {step} at {x},{y} op {op}:\n{Describe(p)}\n== built again ==\n{Describe(q)}");
        }
    }

    private static string Describe(InteractivePage p) => p.Page.Boxes.Dump() + "\n--\n" + p.Page.Fragments.Dump();
}
