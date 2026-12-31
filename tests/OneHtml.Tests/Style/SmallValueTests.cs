using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Viewport lengths, <c>overscroll-behavior: chain</c>, the <c>caret</c> shorthand and <c>shape()</c> with a position after <c>from</c>.</summary>
public class SmallValueTests
{
    private static ComputedStyle Style(string declarations, StyleContext? context = null)
    {
        Document doc = Document.Parse("<!doctype html><p id=p style='" + declarations + "'>x</p>");
        return DocumentStyles.Create(doc, context ?? StyleContext.Default).GetStyle(doc.GetElementById("p"));
    }

    [Theory]
    [InlineData("calc(100svh - 80px)")]
    [InlineData("calc(100vh - 80px)")]
    [InlineData("calc(100dvh - 80px)")]
    public void A_whole_viewport_is_the_viewport_to_the_last_digit(string height)
    {
        StyleContext context = StyleContext.Default with { Media = StyleContext.Default.Media with { Height = 937 } };
        Assert.Equal("857px", Style("height:" + height, context).GetComputedValue("height"));
    }

    [Theory]
    [InlineData("overscroll-behavior", "chain")]
    [InlineData("overscroll-behavior-x", "chain")]
    [InlineData("overscroll-behavior-y", "chain")]
    [InlineData("overscroll-behavior-block", "chain")]
    public void Overscroll_behavior_takes_chain(string property, string value) => Assert.Equal(value, Style(property + ":" + value).GetComputedValue(property));

    [Theory]
    [InlineData("auto", "auto", "auto", "auto")]
    [InlineData("red", "rgb(255, 0, 0)", "auto", "auto")]
    [InlineData("manual block red", "rgb(255, 0, 0)", "manual", "block")]
    [InlineData("underscore auto", "auto", "auto", "underscore")]
    [InlineData("rgb(255, 0, 0) rgb(0, 0, 255) bar", "rgb(255, 0, 0) rgb(0, 0, 255)", "auto", "bar")]
    public void The_caret_shorthand_sets_its_three_longhands(string value, string color, string animation, string shape)
    {
        ComputedStyle s = Style("color:black;caret:" + value);
        if (color != "auto")
        {
            Assert.Equal(color, s.GetComputedValue("caret-color"));
        }

        Assert.Equal(animation, s.GetComputedValue("caret-animation"));
        Assert.Equal(shape, s.GetComputedValue("caret-shape"));
    }

    [Theory]
    [InlineData("red bar blue")]
    [InlineData("bar block")]
    [InlineData("auto auto auto auto")]
    [InlineData("manual manual")]
    public void A_caret_value_naming_a_longhand_twice_is_dropped(string value) =>
        Assert.Equal("auto", Style("caret:" + value).GetComputedValue("caret-shape"));

    [Fact]
    public void A_shape_may_start_at_a_position_named_by_keywords() =>
        Assert.True(DeclarationSupport.IsSupported("clip-path", CssTree.ParseComponentValueList("shape(from top left, line to 1px 2px)").Values));

    // CSS Shapes 2 section 3.2: an end point is a position when absolute, and a keyword of hline or vline goes with `to` alone.
    [Theory]
    [InlineData("shape(from 20px 40px, curve to top left with 10px 30px)", "shape(from 20px 40px, curve to left top with 10px 30px)")]
    [InlineData("shape(from bottom right, curve to left with center right / bottom center)", "shape(from right bottom, curve to left center with right center / center bottom)")]
    [InlineData("shape(from 0 0, hline to x-end, vline by 3%)", "shape(from 0px 0px, hline to x-end, vline by 3%)")]
    public void A_shape_writes_its_positions_in_their_canonical_order(string written, string expected)
    {
        var value = CssTree.ParseComponentValueList(written).Values;
        Assert.True(DeclarationSupport.IsSupported("clip-path", value));
        Assert.Equal(expected, SpecifiedValueText.Serialize("clip-path", value));
    }

    [Fact]
    public void A_relative_horizontal_line_takes_no_keyword() =>
        Assert.False(DeclarationSupport.IsSupported("clip-path", CssTree.ParseComponentValueList("shape(from 1px 1px, hline by left)").Values));

    // A value longer than one match reads is judged item by item where it is a list, and is not supported otherwise.
    [Theory]
    [InlineData("clip-path", "shape(from 0 0, ", "line to 1px 2px, ", "close)", true)]
    [InlineData("clip-path", "shape(from 0 0, ", "line to left, ", "nonsense)", false)]
    [InlineData("clip-path", "shape(from 0 0, line to left", " ", " left)", false)]
    [InlineData("clip-path", "shape(from 0 0, curve to 1px 1px with ", "(1px 1px /) ", ")", false)]
    [InlineData("clip-path", "polygon(", "1px 2px, ", "3px 4px)", true)]
    [InlineData("clip-path", "polygon(evenodd, ", "1px 2px, ", "3px 4px)", true)]
    [InlineData("clip-path", "polygon(", "1px 2px, ", "3px)", false)]
    public void A_long_value_is_still_judged(string property, string head, string repeated, string tail, bool expected)
    {
        string part = repeated == " " ? " line to left" : repeated;
        string text = head + string.Concat(System.Linq.Enumerable.Repeat(part, 3000)) + tail;
        Assert.Equal(expected, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(text).Values));
    }
}
