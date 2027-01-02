using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>scroll-timeline and view-timeline expand to their longhands (Scroll-driven Animations 1).</summary>
public class TimelineShorthandTests
{
    private static string[] Expand(string shorthand, string value)
    {
        ShorthandExpansion e = Shorthands.Expand(shorthand, CssTree.ParseComponentValueList(value).Values);
        Assert.Equal(ShorthandStatus.Expanded, e.Status);
        return [.. e.Longhands.Select(l => l.Value.Raw.ToString().Trim())];
    }

    [Fact]
    public void The_lists_are_split_into_the_longhands()
    {
        Assert.Equal(["--a, none", "x, block"], Expand("scroll-timeline", "--a x, none"));
        Assert.Equal(["--a, --b", "inline, block", "1px 2px, auto"], Expand("view-timeline", "--a 1px 2px inline, --b"));
    }

    [Theory]
    [InlineData("scroll-timeline", "auto")]
    [InlineData("scroll-timeline", "--a --b")]
    [InlineData("scroll-timeline", "--a 1px")]
    [InlineData("view-timeline", "--a 1px x 2px")]
    [InlineData("view-timeline", "--a red")]
    [InlineData("view-timeline", ",")]
    public void A_value_outside_the_grammar_is_invalid(string shorthand, string value) =>
        Assert.Equal(ShorthandStatus.Invalid, Shorthands.Expand(shorthand, CssTree.ParseComponentValueList(value).Values).Status);

    // Scroll-driven Animations 1: view() takes its two insets as one value, and neither function takes other names.
    [Theory]
    [InlineData("animation-timeline", "view(1px y 3px)", false)]
    [InlineData("animation-timeline", "view(1px 3px y)", true)]
    [InlineData("timeline-trigger-source", "scroll(abc)", false)]
    [InlineData("timeline-trigger-source", "view(1px 2px 3px)", false)]
    [InlineData("timeline-trigger-source", "--a, scroll(x root)", true)]
    public void The_arguments_of_timeline_functions_are_checked(string property, string value, bool valid) =>
        Assert.Equal(valid, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));
}
