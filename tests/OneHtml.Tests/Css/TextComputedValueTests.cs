using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>The computed forms of the text properties (CSS Text, Text Decoration and Inline).</summary>
public class TextComputedValueTests
{
    private static string Computed(string declarations, string property)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div id=t style='font-size:20px;" + declarations + "'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        return styles.GetStyle(doc.GetElementById("t")).GetComputedValue(property);
    }

    [Theory]
    [InlineData("tab-size:0.5in", "tab-size", "48px")]
    [InlineData("tab-size:4", "tab-size", "4")]
    [InlineData("letter-spacing:0px", "letter-spacing", "normal")]
    [InlineData("text-fit:grow consistent", "text-fit", "grow")]
    [InlineData("text-emphasis-style:filled", "text-emphasis-style", "circle")]
    [InlineData("text-emphasis-style:open;writing-mode:vertical-rl", "text-emphasis-style", "open sesame")]
    [InlineData("text-emphasis:dot red", "text-emphasis-style", "dot")]
    [InlineData("text-emphasis:open sesame", "text-emphasis-color", "rgb(0, 0, 0)")]
    [InlineData("text-box-edge:text alphabetic", "text-box-edge", "alphabetic")]
    [InlineData("text-box-edge:alphabetic", "text-box-edge", "alphabetic")]
    [InlineData("text-box:trim-end alphabetic", "text-box-edge", "alphabetic")]
    [InlineData("text-underline-offset:calc(200% - 0px)", "text-underline-offset", "200%")]
    [InlineData("text-shadow:red 1px 1px calc(-1px)", "text-shadow", "rgb(255, 0, 0) 1px 1px 0px")]
    [InlineData("writing-mode:tb", "writing-mode", "vertical-rl")]
    public void ComputedText(string declarations, string property, string expected) => Assert.Equal(expected, Computed(declarations, property));

    [Theory]
    [InlineData("text-spacing:auto auto")]
    [InlineData("text-spacing:none no-autospace")]
    public void KeywordsThatStandAloneAreRefused(string declaration) => Assert.Equal(Computed("", "text-autospace"), Computed(declaration, "text-autospace"));
}
