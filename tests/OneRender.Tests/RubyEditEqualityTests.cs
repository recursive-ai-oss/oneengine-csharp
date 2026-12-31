using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static OneRender.Tests.StructuralEditEqualityTests;

namespace OneRender.Tests;

/// <summary>
/// Edits on pages with ruby give what a build of the same document gives, and make only the boxes around the ruby they touch (CSS Ruby 1
/// section 2 pairs and wraps the boxes of several elements together, so those are made as one).
/// </summary>
[Collection("ContainedLayoutSwitch")]
public class RubyEditEqualityTests
{
    private const string Head = "<!DOCTYPE html><style>body{font:16px/1.5 Liberation Serif}.c{color:#c00}.b{font-weight:bold}.r{display:ruby}.t{display:ruby-text}"
        + ".a{display:ruby-base}.i{display:inline}.k{display:block}.br{display:block ruby}.n{display:none}.s{display:contents}.f{float:left}.p{position:absolute}"
        + "rbc{position:relative}p::first-line{color:#06c}div::first-letter{font-size:1.5em}rt::before{content:\"~\"}.c::after{content:\"a\";display:ruby-text}</style><body>";

    private const string Body = "<div>one <ruby>a<rt>1</rt> b<rp>(</rp><rt>2</rt></ruby> two</div>"
        + "<p>three <rb>c</rb> <rt>3</rt> <span>four <rt>4</rt></span></p>"
        + "<div class=br>d<rt>5</rt></div>"
        + "<p><ruby><rbc><rb>e</rb><rb>f</rb></rbc><rtc><rt>6</rt><rt>7</rt></rtc><rtc><rt>89</rt></rtc></ruby> <span>five</span></p>"
        + "<div><p>six</p>seven <ruby><ruby>g<rt>h</rt></ruby><rt>i</rt></ruby><p>eight</p></div>";

    private static readonly string[] Names = ["span", "ruby", "rt", "rb", "rp", "rtc", "rbc", "div"];
    private static readonly string[] Classes = ["c", "b", "r", "t", "a", "i", "k", "br", "n", "s", "f", "p", ""];
    private static readonly string[] Texts = [" ", "x", "kan ji", "\n  ", "漢"];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void RandomEditsAmongRubyEqualAFreshPage(int seed) => Run(seed, 60);

    // Lines too narrow for the bases, so that they break, and preserved tabs, whose stops go by where the line has got to.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomEditsAmongBrokenRubyEqualAFreshPage(int seed) =>
        Run(seed, 60, "<style>body{width:45px;word-break:break-all;white-space:pre-wrap;tab-size:3}</style><ruby>\tkanji<rt>kana kana</rt></ruby>");

    private static void Run(int seed, int steps, string more = "")
    {
        MutableDocument md = MutableDocument.Parse(Head + more + Body);
        var p = InteractivePage.Create(md, Options());
        var rng = new Random(seed);
        var log = new StringBuilder();
        for (int step = 0; step < steps; step++)
        {
            for (int k = rng.Next(1, 4); k > 0; k--)
            {
                log.Append(Edit(md, rng)).Append(';');
            }

            AssertSameAsFresh(p, md, $"seed {seed} step {step}: {log}");
            log.Clear();
        }
    }

    private static string Edit(MutableDocument md, Random rng)
    {
        MutableNode body = Elements(md).First(e => e.LocalName == "body");
        List<MutableNode> all = Nodes(body);
        List<MutableNode> elements = [body, .. all.Where(n => n.Kind == NodeKind.Element)];
        MutableNode into = elements[rng.Next(elements.Count)];
        MutableNode before = default;
        List<MutableNode> kids = Children(into);
        if (kids.Count > 0 && rng.Next(3) > 0)
        {
            before = kids[rng.Next(kids.Count)];
        }

        int op = rng.Next(all.Count > 60 ? 2 : 6);
        if (op == 0 && all.Count > 8)
        {
            all[rng.Next(all.Count)].Remove();
            return "remove";
        }

        if (op is 0 or 1)
        {
            MutableNode on = elements[rng.Next(elements.Count)];
            string value = Classes[rng.Next(Classes.Length)];
            on.SetAttribute("class", value);
            return "class " + on.LocalName + "=" + value;
        }

        if (op == 2 && all.Count > 0)
        {
            MutableNode moved = all[rng.Next(all.Count)];
            if (moved != into && !Nodes(moved).Contains(into) && moved != before)
            {
                into.InsertBefore(moved, before);
                return "move into " + into.LocalName;
            }
        }

        if (op is 3 or 4)
        {
            string name = Names[rng.Next(Names.Length)];
            MutableNode made = md.CreateElement(name);
            if (rng.Next(2) == 0)
            {
                made.AppendChild(md.CreateTextNode(Texts[rng.Next(Texts.Length)]));
            }

            into.InsertBefore(made, before);
            return $"<{name}> into {into.LocalName}";
        }

        string text = Texts[rng.Next(Texts.Length)];
        into.InsertBefore(md.CreateTextNode(text), before);
        return $"'{text}' into {into.LocalName}";
    }

    private static IEnumerable<MutableNode> Elements(MutableDocument md) => Nodes(md.Root).Where(n => n.Kind == NodeKind.Element);

    private static List<MutableNode> Children(MutableNode n)
    {
        var list = new List<MutableNode>();
        for (MutableNode c = n.FirstChild; c != default; c = c.NextSibling)
        {
            list.Add(c);
        }

        return list;
    }

    private static List<MutableNode> Nodes(MutableNode root)
    {
        var list = new List<MutableNode>();
        var stack = new Stack<MutableNode>(Children(root));
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            list.Add(n);
            foreach (MutableNode c in Children(n))
            {
                stack.Push(c);
            }
        }

        return list;
    }

    // The copies of boxes that carry first-line styles follow their boxes into ruby columns.
    [Theory]
    [InlineData("<p><rt></rt></p>")]
    [InlineData("<p><ruby>a<rt>1</rt></ruby></p>")]
    [InlineData("<p><span><rb><b>c</b></rb> <rt><i>3</i></rt></span></p>")]
    [InlineData("<p><ruby><rb><span>a</span></rb><rt><span style='float:left'>f</span>1</rt></ruby></p>")]
    public void AFirstLineStyleOnRubyLaysOut(string body)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>p::first-line{color:#06c}rt::before{content:'~'}</style><body>" + body);
        var p = InteractivePage.Create(md, Options());
        Assert.Null(p.Page.Boxes.CheckLinks());
    }

    // One ruby edit on a page of 400 paragraphs makes the boxes of one paragraph, not of the page.
    [Theory]
    [InlineData("append")]
    [InlineData("text")]
    [InlineData("remove")]
    [InlineData("outside")]
    public void ARubyEditOnALargePageMakesFewBoxes(string edit)
    {
        var sb = new StringBuilder("<!DOCTYPE html><style>body{font:16px/1.5 Liberation Serif}</style><body>");
        for (int i = 0; i < 400; i++)
        {
            sb.Append("<div><p><ruby>a<rt>1</rt>b<rt>2</rt></ruby> <span>text</span></p></div>");
        }

        sb.Append("<div id=here><p id=p><ruby id=r>c<rt id=t>3</rt>d<rt>4</rt></ruby> <span id=s>text</span></p></div>");
        MutableDocument md = MutableDocument.Parse(sb.ToString());
        var p = InteractivePage.Create(md, Options());
        int all = p.Page.Boxes.BoxesMade;
        switch (edit)
        {
            case "append":
                Find(md, "r").AppendChild(md.CreateElement("rt"));
                break;
            case "text":
                Find(md, "t").AppendChild(md.CreateTextNode("more"));
                break;
            case "remove":
                Find(md, "t").Remove();
                break;
            default:
                Find(md, "s").AppendChild(md.CreateElement("b"));
                break;
        }

        AssertSameAsFresh(p, md, edit);
        Assert.Equal(0, p.MutationRebuildCount);
        Assert.True(p.Page.Boxes.BoxesMade * 50 < all, $"{p.Page.Boxes.BoxesMade} of {all} boxes made");
        TestContext.Current.TestOutputHelper?.WriteLine($"{edit}: {p.Page.Boxes.BoxesMade} of {all} boxes made");
    }
}
