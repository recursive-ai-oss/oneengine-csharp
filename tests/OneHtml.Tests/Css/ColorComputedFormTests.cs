using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public class ColorComputedFormTests
{
    private static string Computed(string color)
    {
        var document = Document.Parse("<p id=t style='font-size: 20px; color: " + color + "'>x</p>");
        return DocumentStyles.Create(document).GetStyle(document.GetElementById("t")).GetComputedValue("color");
    }

    [Theory]
    [InlineData("color(srgb calc(50% + (sign(1em - 10px) * 10%)) 0 0)", "color(srgb 0.6 0 0)")]
    [InlineData("color-mix(in srgb, red 50%)", "color(srgb 1 0 0 / 0.5)")]
    [InlineData("color-mix(in srgb, red 30%, green 60%, blue 90%)", "color(srgb 0.166667 0.16732 0.5)")]
    [InlineData("color-mix(in srgb, red 0%, green 0%, blue 0%)", "color(srgb 0.25 0.12549 0.5 / 0)")]
    [InlineData("color-mix(in srgb, color(srgb -2 -3 -4 / -5), color(srgb -4 -6 -8 / -10))", "color(srgb 0 0 0 / 0)")]
    [InlineData("rgb(from rgb(20% 40% 60%) r r r / r)", "color(srgb 0.2 0.2 0.2)")]
    [InlineData("rgb(from rgb(none none none / none) r g b)", "color(srgb none none none / none)")]
    public void A_color_computes(string written, string computed) => Assert.Equal(computed, Computed(written));

    // A percentage of a channel is a number, so it cannot be added to a length.
    [Fact]
    public void A_channel_that_mixes_percentages_and_lengths_is_no_color() => Assert.False(CssColor.TryParse("rgb(sign(0% - 0px), 0, 0)", out _));

    // Every argument of an n-ary mix is bounded by the argument limit of the function, so a long list is refused without work per pair.
    [Fact]
    public void A_mix_of_very_many_colors_is_refused()
    {
        string text = "color-mix(in srgb, " + string.Join(", ", Enumerable.Repeat("red", 10_000)) + ")";
        Assert.False(CssColor.TryParse(text, out _));
    }

    // Each alpha() takes its origin's channels as they are: parsing the origin again would double the work at every level.
    [Fact]
    public void Nested_alpha_does_not_multiply_the_work_of_its_origin()
    {
        string row = "color-mix(in srgb, " + string.Join(", ", Enumerable.Repeat("currentcolor", 30)) + ")";
        string text = "color-mix(in srgb, " + string.Join(", ", Enumerable.Repeat(row, 30)) + ")";
        for (int i = 0; i < 7; i++)
        {
            text = "alpha(from " + text + " / 0.5)";
        }

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        Assert.True(CssColor.TryParse(text, out _));
        Assert.True(System.GC.GetAllocatedBytesForCurrentThread() - before < 40_000_000);
    }
}
