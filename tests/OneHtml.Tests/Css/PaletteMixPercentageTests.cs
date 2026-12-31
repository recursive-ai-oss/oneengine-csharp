using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Calculated percentages of a computed <c>palette-mix()</c> stay percentages from 0% to 100% (CSS Values 4 section 10.9).</summary>
public class PaletteMixPercentageTests
{
    [Theory]
    [InlineData("calc(5% * 4)", "palette-mix(in lch, --a 20%, --b)")]
    [InlineData("calc(infinity * 1%)", "palette-mix(in lch, --a 100%, --b)")]
    [InlineData("calc(-infinity * 1%)", "palette-mix(in lch, --a 0%, --b)")]
    [InlineData("calc(NaN * 1%)", "palette-mix(in lch, --a 0%, --b)")]
    [InlineData("calc(1 / 0)", "normal")]
    public void TheyAreClamped(string percentage, string expected)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div id=t style='font-palette:palette-mix(in lch, --a " + percentage + ", --b)'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("font-palette"));
    }
}
