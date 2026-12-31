using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public class FontSerializationTests
{
    private static Dictionary<string, string> Longhands(string font)
    {
        ShorthandExpansion expansion = Shorthands.Expand("font", CssTree.ParseComponentValueList(font).Values);
        return expansion.Longhands!.ToDictionary(l => l.Name, l => l.Keyword == CssWideKeyword.None ? l.Value.Raw.ToString() : Initial(l.Name));
    }

    // A longhand the shorthand leaves out is at its initial value.
    private static string Initial(string name) => name switch { "font-kerning" or "font-optical-sizing" => "auto", "font-size-adjust" => "none", _ => "normal" };

    [Theory]
    [InlineData("font-width", "ultra-condensed", "ultra-condensed medium serif")]
    [InlineData("font-width", "62.5%", "extra-condensed medium serif")]
    [InlineData("font-width", "101%", "")]
    [InlineData("font-variant-caps", "small-caps", "small-caps medium serif")]
    [InlineData("font-variant-caps", "titling-caps", "")]
    public void TheFontShorthandIsRebuiltFromLonghandsThatFitIt(string name, string value, string expected)
    {
        Dictionary<string, string> longhands = Longhands("medium serif");
        Assert.True(longhands.ContainsKey(name));
        longhands[name] = value;
        Assert.Equal(expected, Shorthands.SerializeFonts("font", n => longhands.GetValueOrDefault(n, string.Empty)));
    }

    [Fact]
    public void FontVariantWritesTheValuesThatAreNotNormal()
    {
        Dictionary<string, string> longhands = Longhands("12px serif");
        longhands["font-variant-numeric"] = "tabular-nums";
        Assert.Equal("tabular-nums", Shorthands.SerializeFonts("font-variant", n => longhands.GetValueOrDefault(n, string.Empty)));
    }

    [Theory]
    [InlineData("oblique 45deg 24px serif", true)]
    [InlineData("oblique -90deg 24px serif", true)]
    [InlineData("oblique calc(100deg) 24px serif", true)]
    [InlineData("oblique 100deg 24px serif", false)]
    [InlineData("oblique -1.6rad 24px serif", false)]
    public void TheShorthandTakesAnObliqueAngleWithinARightAngle(string font, bool valid) =>
        Assert.Equal(valid, Shorthands.Expand("font", CssTree.ParseComponentValueList(font).Values).Longhands is { Count: > 0 });
}
