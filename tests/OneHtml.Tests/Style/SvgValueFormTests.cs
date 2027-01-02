using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>How some values of SVG properties are written, and what a disabled attribute says on a style element.</summary>
public class SvgValueFormTests
{
    private static string Of(string html, string property)
    {
        DocumentStyles styles = CascadeTests.Styles(html);
        return styles.GetStyle(styles.Document.GetElementById("t")).GetPropertyValue(property);
    }

    [Fact]
    public void ADashArrayIsSerializedWithCommas() =>
        Assert.Equal("10pt, 20%, 30pc, 40in", SpecifiedValueText.Serialize("stroke-dasharray", CssTree.ParseComponentValueList("10pt 20% 30pc 40in").Values));

    [Theory]
    [InlineData("<style disabled>p{color:red}</style>", "red")]
    [InlineData("<svg><style disabled>p{color:red}</style></svg>", "red")]
    public void AStyleElementHasNoDisabledAttribute(string sheet, string expected) =>
        Assert.Equal(expected, Of("<!doctype html>" + sheet + "<p id=t>x</p>", "color"));
}
