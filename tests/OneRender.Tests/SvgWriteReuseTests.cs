using System;
using System.Collections.Generic;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Tree;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>An inline svg written again after an edit, taking over what stood, reads as one written from nothing.</summary>
public class SvgWriteReuseTests
{
    private const string Svg = "http://www.w3.org/2000/svg";

    private const string Page = "<!DOCTYPE html><style>.a{fill:green}.b rect{stroke:blue;stroke-width:2px}g.c{color:red}.d{fill:currentColor}"
        + ".e{clip-path:url(#k)}.f{clip-path:inset(1px)}.g{display:contents}.h{text-shadow:1px 1px red}.i{font-size:2em}.j{--w:7;fill:var(--p, teal)}</style>"
        + "<body><svg id=s width=300 height=200><defs><clipPath id=k><rect width=50 height=50 /></clipPath></defs>"
        + "<g id=g1 class=b><rect width=10 height=10 /><path d='M0 0L9 9' /><text x=5 y=20>one<tspan>two</tspan></text></g>"
        + "<g id=g2><circle cx=40 cy=40 r=5 /><rect x=20 width=10 height=10 clip-path=url(#k) /><use href=#g1 x=100 /></g>"
        + "<g id=g3><rect y=60 width=10 height=10 style='fill:red' /><line x2=30 y2=30 stroke=black /></g></svg>";

    private static readonly string[] Names = ["class", "style", "fill", "x", "width", "transform", "clip-path", "stroke-width", "d", "data-x", "id"];

    private static readonly string[][] Values =
    [
        ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "a d"],
        ["fill:blue", "color:lime", "font-size:20px", "transform:translate(3px,4px)", "display:none", "--p:pink", "clip-path:circle(4px)", ""],
        ["red", "url(#k)", "currentColor"],
        ["1", "33", "2em", "calc(1px + 2px)", "var(--w)"],
        ["12", "50%"],
        ["translate(5)", "rotate(9)", "bad("],
        ["url(#k)", "none", "inset(2px)"],
        ["3", "1em"],
        ["M1 1L5 5", "M2 2h8"],
        ["<&\"", "y"],
        ["k2", "g9"],
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void WritingAgainEqualsWritingAfresh(int seed)
    {
        var random = new Random(seed);
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };
        MutableDocument md = MutableDocument.Parse(Page);
        InteractivePage p = InteractivePage.Create(md, options);
        p.Flush();
        var log = new List<string>();
        int reused = 0;
        for (int step = 0; step < 150; step++)
        {
            MutableNode svg = md.Root.QuerySelector("#s")!;
            MutableNode[] inside = md.Root.QuerySelectorAll("#s *").ToArray();
            MutableNode at = inside[random.Next(inside.Length)];
            int kind = random.Next(10);
            if (kind < 5)
            {
                int name = random.Next(Names.Length);
                string value = Values[name][random.Next(Values[name].Length)];
                at.SetAttribute(Names[name], value);
                log.Add($"{at.LocalName} {Names[name]}={value}");
            }
            else if (kind == 5)
            {
                if (at.Attributes.Count > 0)
                {
                    string name = at.Attributes.ElementAt(random.Next(at.Attributes.Count)).LocalName;
                    at.RemoveAttribute(name);
                    log.Add($"{at.LocalName} -{name}");
                }
            }
            else if (kind == 6 && inside.Length < 60)
            {
                string tag = new[] { "rect", "g", "text", "tspan", "path" }[random.Next(5)];
                MutableNode added = md.CreateElementNS(Svg, tag);
                added.SetAttribute("width", "5");
                added.SetAttribute("height", "5");
                MutableNode host = random.Next(3) == 0 ? svg : at;
                host.InsertBefore(added, random.Next(2) == 0 ? host.FirstChild : default);
                log.Add($"{tag} into {host.LocalName}");
            }
            else if (kind == 7 && inside.Length > 8)
            {
                at.Remove();
                log.Add("remove " + at.LocalName);
            }
            else if (kind == 8)
            {
                at.AppendChild(md.CreateTextNode("t<" + step));
                log.Add("text in " + at.LocalName);
            }
            else
            {
                // Nothing but a style change above everything.
                svg.SetAttribute("class", Values[0][random.Next(Values[0].Length)]);
                log.Add("svg class");
            }

            p.Flush();
            InteractivePage fresh = InteractivePage.Create(MutableDocument.Create(md.Snapshot().Document), options);
            fresh.Flush();
            (string edited, SvgWriteCache? cache) = Drawing(p);
            Assert.True(edited == Drawing(fresh).Markup, $"seed {seed} step {step}: {string.Join("; ", log.TakeLast(6))}\n{edited}\n{Drawing(fresh).Markup}");
            reused += cache?.Reused ?? 0;
        }

        Assert.True(reused > 200, "tags taken over: " + reused);
    }

    [Fact]
    public void OnlyWhatChangedIsWrittenAnew()
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><svg id=s>" + string.Concat(Enumerable.Range(0, 50).Select(i => $"<rect x={i} width=1 height=1 />")) + "</svg>");
        InteractivePage p = InteractivePage.Create(md, options);
        p.Flush();
        MutableNode rect = md.Root.QuerySelector("rect")!;
        for (int i = 2; i < 5; i++)
        {
            rect.SetAttribute("width", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            p.Flush();

            // A drawing is written when it is read.
            Drawing(p);
        }

        SvgWriteCache cache = Drawing(p).Cache!;
        Assert.Equal((49, 1), (cache.Reused, cache.Kept));
    }

    private static (string Markup, SvgWriteCache? Cache) Drawing(InteractivePage p)
    {
        StyledTree tree = p.Page.Styled;
        StyledNode svg = tree.FindBySource(p.Page.Document.GetElementById("s").Index);
        return (tree.ReplacedSourceOf(svg.Index)!.ToString(), tree.SvgWritesOf(svg.Index));
    }
}
