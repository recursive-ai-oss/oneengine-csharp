using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>CSS Syntax 3 section 5: the end of a style sheet or a style attribute closes every block and function still open.</summary>
public class EndOfInputTests
{
    private static string Prop(string html, string property)
    {
        DocumentStyles s = CascadeTests.Styles(html);
        return s.GetStyle(s.Document.GetElementById("x")).GetPropertyValue(property);
    }

    private static string Attribute(string declaration, string property) => Prop($"<div id=x style='{declaration}'></div>", property);

    private static string Sheet(string declaration, string property) => Prop($"<style>#x {{ {declaration}</style><div id=x></div>", property);

    [Theory]
    [InlineData("transform", "translateX(40px", ")")]
    [InlineData("width", "calc(1px + min(2px", "))")]
    [InlineData("width", "calc((1px + 2px", "))")]
    [InlineData("margin-left", "max(1px, min(7px, calc(3px", ")))")]
    [InlineData("color", "rgb(0 128 0", ")")]
    [InlineData("grid-template-columns", "[a] 10px [b", "]")]
    [InlineData("background-image", "linear-gradient(red, blue", ")")]
    [InlineData("background-image", "image-set(url(a.png", "))")]
    [InlineData("font-family", "a, \"b", "\"")]
    public void WhatIsOpenAtTheEndIsClosed(string property, string value, string closers)
    {
        string initial = Attribute("", property);
        string closed = Attribute($"{property}: {value}{closers}", property);
        Assert.NotEqual(initial, closed);
        Assert.Equal(closed, Attribute($"{property}: {value}", property));
        Assert.Equal(closed, Sheet($"{property}: {value}", property));
    }

    [Fact]
    public void AShorthandIsClosedBeforeItIsExpanded() =>
        Assert.Equal(Attribute("margin: 1px calc(1px + 2px)", "margin-left"), Attribute("margin: 1px calc(1px + 2px", "margin-left"));

    [Fact]
    public void AValueThatIsWrongWhenClosedIsStillDropped()
    {
        Assert.Equal(Attribute("", "width"), Attribute("width: calc(1px +", "width"));
        Assert.Equal(Attribute("", "transform"), Attribute("transform: translateX(40px; color: red", "transform"));
        Assert.Equal(Attribute("", "transform"), Attribute("transform: translateX(40px !important", "transform"));
    }

    // What a setter or CSS.supports() asks of a value the end of the text cut off.
    [Theory]
    [InlineData("transform", "translateX(40px", "translateX(40px)")]
    [InlineData("filter", "blur(1px", "blur(1px)")]
    [InlineData("clip-path", "circle(1px", "circle(1px)")]
    [InlineData("background-image", "linear-gradient(red, blue", "linear-gradient(red, blue)")]
    [InlineData("background-image", "url(\"a.png\"", "url(\"a.png\")")]
    [InlineData("grid-template-columns", "repeat(2, 1px", "repeat(2, 1px)")]
    [InlineData("content", "counter(a", "counter(a)")]
    [InlineData("content", "\"a", "\"a\"")]
    [InlineData("top", "anchor(top", "anchor(top)")]
    [InlineData("width", "calc-size(auto, size", "calc-size(auto, size)")]
    [InlineData("width", "calc(1px + 2px /* ", "calc(3px)")]
    public void ASetValueTheEndLeavesOpenIsTaken(string property, string value, string text)
    {
        ComponentValueList values = CssTree.ParseComponentValueList(value).Values;
        Assert.True(DeclarationSupport.IsSupported(property, values));
        Assert.Equal(text, SpecifiedValueText.Serialize(property, values));
    }

    [Fact]
    public void ASetShorthandTheEndLeavesOpenIsExpanded()
    {
        ShorthandExpansion expansion = Shorthands.Expand("margin", CssTree.ParseComponentValueList("1px calc(2px").Values);
        Assert.Equal(ShorthandStatus.Expanded, expansion.Status);
        Assert.Equal("calc(2px)", CssSerializer.Serialize(expansion.Longhands[1].Value).Trim());
    }

    // A custom property computes to its text as written; where it is used, the end of the substituted value closes it.
    [Fact]
    public void ACustomPropertyKeepsItsTextAndItsUseIsClosed()
    {
        Assert.Equal("translateX(40px", Attribute("--a: translateX(40px", "--a"));
        Assert.Equal("translateX(40px)", Prop("<div style='--a: translateX(40px'><div id=x style='transform: var(--a)'></div></div>", "transform"));
        Assert.Equal(Attribute("", "transform"), Prop("<div style='--a: translateX(40px'><div id=x style='transform: var(--a) scale(2)'></div></div>", "transform"));
        Assert.Equal(Attribute("width: calc(3px)", "width"), Attribute("width: var(--none, calc(3px", "width"));
        Assert.Equal(Attribute("margin: calc(5px)", "margin-left"), Attribute("margin: var(--none, calc(5px", "margin-left"));
    }
}
