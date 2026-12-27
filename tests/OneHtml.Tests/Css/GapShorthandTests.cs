using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>The shorthands of CSS Gap Decorations 1: what they expand to and how they are written back.</summary>
public class GapShorthandTests
{
    private static Dictionary<string, string>? Expand(string name, string value)
    {
        ShorthandExpansion e = Shorthands.Expand(name, CssTree.ParseComponentValueList(value).Values);
        return e.Status == ShorthandStatus.Expanded
            ? e.Longhands.ToDictionary(l => l.Name, l => l.Keyword != CssWideKeyword.None ? CssWideKeywords.ToCss(l.Keyword) : CssSerializer.Serialize(l.Value).Trim())
            : null;
    }

    [Theory]
    [InlineData("blue 10px", "10px", "none", "blue")]
    [InlineData("repeat(auto, blue 6px, 5px solid red)", "repeat(auto, 6px, 5px)", "repeat(auto, none, solid)", "repeat(auto, blue, red)")]
    [InlineData("thick, repeat(2, 1px dotted), dashed lime", "thick, repeat(2, 1px), medium", "none, repeat(2, dotted), dashed", "currentcolor, repeat(2, currentcolor), lime")]
    public void RuleListsSplitByComponent(string value, string width, string style, string color)
    {
        Dictionary<string, string> l = Expand("rule", value)!;
        Assert.Equal(6, l.Count);
        Assert.Equal(width, l["row-rule-width"]);
        Assert.Equal(style, l["column-rule-style"]);
        Assert.Equal(color, l["column-rule-color"]);
    }

    [Theory]
    [InlineData("column-rule", "1px,")]
    [InlineData("column-rule", "repeat(auto, red), repeat(auto, red)")]
    [InlineData("column-rule", "repeat(0, red)")]
    [InlineData("column-rule", "repeat(2, repeat(2, red))")]
    [InlineData("row-rule", "1px 2px")]
    [InlineData("rule-inset", "10")]
    [InlineData("rule-inset", "/ 1px")]
    [InlineData("rule-inset", "1px / 2px / 3px")]
    [InlineData("rule-inset-start", "1px 2px")]
    [InlineData("rule-inset-cap", "1px / 2px")]
    [InlineData("rule-break", "around")]
    public void InvalidValuesAreRefused(string name, string value) => Assert.Null(Expand(name, value));

    [Fact]
    public void InsetsFillTheOmittedSides()
    {
        Dictionary<string, string> l = Expand("rule-inset", "0 / overlap-join 5%")!;
        Assert.Equal(16 / 2, l.Count);
        Assert.Equal("0px", l["row-rule-inset-cap-end"]);
        Assert.Equal("overlap-join", l["column-rule-inset-junction-start"]);
        Assert.Equal("5%", l["column-rule-inset-junction-end"]);
        Dictionary<string, string> end = Expand("column-rule-inset-end", "calc(1px + 2%)")!;
        Assert.Equal(["column-rule-inset-cap-end", "column-rule-inset-junction-end"], end.Keys.Order());
    }

    [Theory]
    [InlineData("column-rule", "solid 10px blue", "10px solid blue")]
    [InlineData("column-rule", "currentcolor none medium", "medium")]
    [InlineData("rule", "repeat(2, 5px solid red, dotted), 1px", "repeat(2, 5px solid red, dotted), 1px")]
    [InlineData("rule-inset", "10px / 20px", "10px 10px / 20px 20px")]
    [InlineData("rule-inset", "overlap-join overlap-join / overlap-join", "overlap-join")]
    [InlineData("rule-inset-junction", "1px 1px", "1px")]
    [InlineData("rule-width", "thin, repeat(2, 3px)", "thin, repeat(2, 3px)")]
    public void LonghandsAreWrittenBackShortest(string name, string value, string written)
    {
        Dictionary<string, string> l = Expand(name, value)!;
        Assert.Equal(written, Shorthands.SerializeGaps(name, n => l.GetValueOrDefault(n, string.Empty)));
    }

    [Fact]
    public void ListsThatDoNotLineUpHaveNoShorthand()
    {
        var l = new Dictionary<string, string> { ["column-rule-width"] = "1px, 2px", ["column-rule-style"] = "solid", ["column-rule-color"] = "red" };
        Assert.Equal(string.Empty, Shorthands.SerializeGaps("column-rule", n => l.GetValueOrDefault(n, string.Empty)));
        Assert.Null(Shorthands.SerializeGaps("margin", n => string.Empty));
    }

    [Fact]
    public void ComputedStylesReadTheShorthands()
    {
        Document document = Document.Parse("<!doctype html><div id=t style='column-rule: repeat(2, 5px solid red), 1px dotted lime; rule-break: none; row-rule-inset: 4px'></div>");
        ComputedStyle style = DocumentStyles.Create(document).GetStyle(document.GetElementById("t"));
        Assert.Equal("repeat(2, 5px solid red), 1px dotted lime", style.GetComputedValue("column-rule"));
        Assert.Equal("none", style.GetComputedValue("rule-break"));
        Assert.Equal("4px", style.GetPropertyValue("row-rule-inset"));
    }

    [Fact]
    public void ComputedInsetsAndWidthsAreAbsolute()
    {
        Document document = Document.Parse("<!doctype html><div id=t style='font-size:40px; row-rule-inset-cap-start: 0.5em; row-rule-inset-cap-end: 30%; row-rule-width: calc(10px - 1em)'></div>");
        ComputedStyle style = DocumentStyles.Create(document).GetStyle(document.GetElementById("t"));
        Assert.Equal("20px", style.GetComputedValue("row-rule-inset-cap-start"));
        Assert.Equal("30%", style.GetComputedValue("row-rule-inset-cap-end"));
        Assert.Equal("0px", style.GetComputedValue("row-rule-width"));
    }
}
