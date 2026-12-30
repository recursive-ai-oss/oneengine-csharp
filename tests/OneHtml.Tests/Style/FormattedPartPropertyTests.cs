using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

// CSS Pseudo-Elements 4 sections 2.1.1 and 2.2.1: the properties that apply to ::first-line and ::first-letter.
public class FormattedPartPropertyTests
{
    [Theory]
    [InlineData(PseudoElementKind.FirstLine, "vertical-align", "12%")]
    [InlineData(PseudoElementKind.FirstLine, "text-justify", "none")]
    [InlineData(PseudoElementKind.FirstLetter, "vertical-align", "12%")]
    [InlineData(PseudoElementKind.FirstLetter, "text-justify", "inter-word")]
    [InlineData(PseudoElementKind.FirstLetter, "box-shadow", "rgb(10, 20, 30) 10px 20px 30px 40px inset")]
    [InlineData(PseudoElementKind.FirstLetter, "border-image", "linear-gradient(rgb(0, 0, 0), rgb(255, 255, 255)) 10% / 20 / 30px repeat")]
    public void TheDeclaredValueIsComputed(PseudoElementKind kind, string property, string value)
    {
        string pseudo = kind == PseudoElementKind.FirstLine ? "first-line" : "first-letter";
        Document doc = Document.Parse($"<style>div::{pseudo}{{{property}:{value}}}</style><div id=d>text</div>");
        ComputedStyle style = DocumentStyles.Create(doc).GetPseudoStyle(doc.GetElementById("d"), kind)!;
        Assert.Equal(value, style.GetPropertyValue(property));
    }
}
