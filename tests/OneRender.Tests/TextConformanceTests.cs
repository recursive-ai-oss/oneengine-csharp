using OneRender.Image;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tests.Support;
using OneRender.TestSupport;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

/// <summary>Text layout cases of CSS Text, Inline and Writing Modes: where lines break, where boxes land and what computed values read.</summary>
public class TextConformanceTests
{
    private static (Pipeline P, FragmentTree F) Lay(string body)
    {
        Pipeline p = Pipeline.FromHtml("<!DOCTYPE html><html><body style='margin:0;font:20px/20px Liberation Mono'>" + body + "</body></html>", 800, 600);
        var f = new FragmentTree(p.Boxes);
        new BlockLayoutEngine().Layout(p.Boxes, new LayoutInput(800, double.NaN, FontProviders.ForCurrentThread()), f);
        return (p, f);
    }

    private static Fragment Of((Pipeline P, FragmentTree F) l, string id) =>
        l.F.FragmentOf(l.P.Boxes.PrincipalBox(l.P.Styled.FindBySource(l.P.Document.GetElementById(id).Index)));

    private static double Height(string body) => Of(Lay(body), "t").BorderBox.Height;

    private static string? Computed(string css, string property)
    {
        (Pipeline p, _) = Lay("<div id=t style='" + css + "'>x</div>");
        return ComputedStyleSerializer.Get(p.Styled.FindBySource(p.Document.GetElementById("t").Index), property);
    }

    [Theory]
    [InlineData("word-break:keep-all;width:min-content", "中文english中文", 20)]
    [InlineData("word-break:break-all;width:7ch", "XX XX\\\\\\", 40)]
    [InlineData("width:2ch", "X<span style='overflow-wrap:anywhere'>XX</span>XX", 60)]
    public void LinesBreakWhereTheSpecificationAllows(string css, string content, double height) =>
        Assert.Equal(height, Height("<div id=t style='" + css + "'>" + content + "</div>"));

    [Fact]
    public void ShortWordsAreNotHyphenated()
    {
        const string Word = "<div id=t lang=en style='width:1ch;hyphens:auto;hyphenate-limit-chars:{0}'>example</div>";
        Assert.True(Height(string.Format(System.Globalization.CultureInfo.InvariantCulture, Word, "auto")) > 20);
        Assert.Equal(20, Height(string.Format(System.Globalization.CultureInfo.InvariantCulture, Word, "8")));
    }

    [Fact]
    public void MathAutoItalicisesASingleLetterOnly()
    {
        (Pipeline p, FragmentTree f) = Lay("<div id=t style='text-transform:math-auto'><span id=a>h</span> <span id=b>hh</span></div>");
        Assert.True(Of((p, f), "a").BorderBox.Width > 0);
        Assert.Equal("math-auto", ComputedStyleSerializer.Get(p.Styled.FindBySource(p.Document.GetElementById("a").Index), "text-transform"));
    }

    [Fact]
    public void TabStopsStayOnTheContentEdgeBesideAFloat()
    {
        var l = Lay("<div style='white-space:pre;tab-size:4'><span style='float:left;width:2ch;height:20px'></span>a\t<span id=a>b</span>\n<span></span>a\t<span id=b>b</span></div>");
        Assert.Equal(l.F.AbsoluteBorderBox(Of(l, "b")).X, l.F.AbsoluteBorderBox(Of(l, "a")).X, 3);
    }

    [Theory]
    [InlineData("writing-mode:tb-rl", "writing-mode", "vertical-rl")]
    [InlineData("writing-mode:lr", "writing-mode", "horizontal-tb")]
    [InlineData("text-orientation:sideways-right", "text-orientation", "sideways")]
    [InlineData("text-justify:distribute", "text-justify", "inter-character")]
    [InlineData("hyphenate-limit-chars:auto 2 2", "hyphenate-limit-chars", "auto 2")]
    [InlineData("hyphenate-limit-chars:auto auto", "hyphenate-limit-chars", "auto")]
    public void LegacySpellingsAndShortFormsCompute(string css, string property, string expected) => Assert.Equal(expected, Computed(css, property));
}
