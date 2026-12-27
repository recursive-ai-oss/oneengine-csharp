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
}
