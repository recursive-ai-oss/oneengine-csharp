using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class CompatibilityMediaAndMixTests
{
    // Compatibility Standard: -webkit-transform-3d.
    [Theory]
    [InlineData("(-webkit-transform-3d)", true)]
    [InlineData("(-webkit-transform-3d: 1)", true)]
    [InlineData("(-webkit-transform-3d: 0)", false)]
    [InlineData("not all and (-webkit-transform-3d: 0)", true)]
    [InlineData("(-webkit-transform-3d: 2)", false)]
    [InlineData("not all and (-webkit-transform-3d: 2)", false)]
    [InlineData("(min--webkit-transform-3d: 0)", false)]
    [InlineData("not all and (max--webkit-transform-3d: 1)", false)]
    [InlineData("(transform-3d)", false)]
    [InlineData("not all and (transform-3d)", false)]
    public void Webkit_transform_3d_is_a_boolean_feature_that_is_true(string query, bool matches) =>
        Assert.Equal(matches, MediaQueryList.Parse(query).Matches(StyleContext.Default.Media));

    // CSS Color 5 section 3.3: weights that add up to zero leave nothing of either colour, and the mix is transparent.
    [Theory]
    [InlineData("color-mix(in srgb, red 0%, blue)", 1)]
    [InlineData("color-mix(in srgb, red, blue 0%)", 1)]
    [InlineData("color-mix(in srgb, red 0%, blue 0%)", 0)]
    public void Color_mix_weights_that_add_up_to_zero_give_transparent(string color, double alpha)
    {
        Assert.True(CssColor.TryParse(color, out CssColor mixed));
        Assert.Equal(alpha, mixed.Alpha);
    }
}
