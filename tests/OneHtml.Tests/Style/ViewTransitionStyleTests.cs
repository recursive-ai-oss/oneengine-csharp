using System;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public sealed class ViewTransitionStyleTests
{
    private static readonly ViewTransitionPseudoElement Group = new(ViewTransitionPart.Group, "box", ["card"]);

    private static DocumentStyles Styles(string css, StyleContext? context = null) =>
        DocumentStyles.Create(Document.Parse("<!DOCTYPE html><style>" + css + "</style><p>x"), context);

    private static Node Root(DocumentStyles styles) => styles.Document.Root.LastChild;

    private static string Of(DocumentStyles styles, ViewTransitionPseudoElement pseudo, string property, string userAgent = "") =>
        styles.GetViewTransitionStyle(pseudo, styles.GetStyle(Root(styles)), userAgent).GetPropertyValue(property);

    [Theory]
    [InlineData("::view-transition-group(box)", true)]
    [InlineData("html::view-transition-group(*)", true)]
    [InlineData(":root::view-transition-group(.card)", true)]
    [InlineData(":root::view-transition-group(box.card)", true)]
    [InlineData(":root::view-transition-group(*.card)", true)]
    [InlineData(":root::view-transition-group(other)", false)]
    [InlineData(":root::view-transition-group(.other)", false)]
    [InlineData(":root::view-transition-group(box):only-child", false)]
    [InlineData(":root::view-transition-group(box):not(:only-child)", true)]
    [InlineData(":root::view-transition-group(box):not(:not(:only-child))", false)]
    [InlineData(":root::view-transition-group(box):is(:only-child, :not(:only-child))", true)]
    [InlineData(":root::view-transition-group(box):where(:only-child)", false)]
    [InlineData(":root::view-transition-group(box):is(:only-child,)", false)]
    [InlineData(":root::view-transition-group(box):is(:only-child,:bogus(1))", false)]
    [InlineData(":root::view-transition-group(box):is(:bogus)", false)]
    [InlineData(":root::view-transition-group(box):not(:is(:bogus, :only-child))", true)]
    [InlineData(":root::view-transition-old(box)", false)]
    [InlineData("p::view-transition-group(box)", false)]
    public void SelectorsNameThePseudoElement(string selector, bool matches) =>
        Assert.Equal(matches ? "300s" : "auto", Of(Styles(selector + " { animation-duration: 300s }"), Group, "animation-duration"));

    [Fact]
    public void AnElementsOwnTransitionIsNamedThroughIt()
    {
        DocumentStyles styles = Styles("p::view-transition-group(box) { left: 1px } html::view-transition-group(box) { left: 2px }");
        Node paragraph = Root(styles).LastChild.FirstChild;
        Assert.Equal("1px", styles.GetViewTransitionStyle(paragraph, Group, styles.GetStyle(paragraph), "").GetPropertyValue("left"));
        Assert.Equal("2px", Of(styles, Group, "left"));
        Assert.Throws<ArgumentException>(() => styles.GetViewTransitionStyle(default(Node), Group, styles.GetStyle(paragraph), ""));
    }

    [Fact]
    public void OnlyChildAsksForSiblings()
    {
        DocumentStyles styles = Styles(":root::view-transition-new(box):only-child { opacity: 0.5 }");
        Assert.Equal("0.5", Of(styles, new(ViewTransitionPart.New, "box", OnlyChild: true), "opacity"));
        Assert.Equal("1", Of(styles, new(ViewTransitionPart.New, "box"), "opacity"));
    }

    [Fact]
    public void GroupChildrenIsAPseudoElementOfItsOwn()
    {
        DocumentStyles styles = Styles("::view-transition-group-children(box) { left: 1px } ::view-transition-group(box) { left: 2px }");
        Assert.Equal("1px", Of(styles, new(ViewTransitionPart.GroupChildren, "box"), "left"));
        Assert.Equal("2px", Of(styles, Group, "left"));
        Assert.True(SelectorList.TryParse("::view-transition-group-children(*):only-child", out _));
    }

    [Theory]
    [InlineData("::view-transition-group")]
    [InlineData("::view-transition-group()")]
    [InlineData("::view-transition-group(a b)")]
    [InlineData("::view-transition-group(a .b)")]
    [InlineData("::view-transition(a)")]
    [InlineData("::view-transition-old(1)")]
    [InlineData("::view-transition-old(a):not(:hover)")]
    [InlineData("::view-transition-old(a):not(p)")]
    [InlineData("::view-transition:not(:only-child)")]
    public void BadArgumentsDoNotParse(string selector) => Assert.False(SelectorList.TryParse(selector, out _));

    [Fact]
    public void AuthorRulesBeatUserAgentDeclarationsWhichBeatInitialValues()
    {
        DocumentStyles styles = Styles("::view-transition-group(*) { top: 5px } html { --d: 7s } ::view-transition-group(box) { animation-duration: var(--d) }");
        const string UserAgent = "display: block; position: absolute; top: 0; left: 3px; animation-duration: 0.25s";
        Assert.Equal("5px", Of(styles, Group, "top", UserAgent));
        Assert.Equal("3px", Of(styles, Group, "left", UserAgent));
        Assert.Equal("7s", Of(styles, Group, "animation-duration", UserAgent));
        Assert.Equal("block", Of(styles, Group, "display", UserAgent));
    }

    [Fact]
    public void AnEscapedAsteriskIsANameNotTheUniversalSelector()
    {
        DocumentStyles styles = Styles("::view-transition-group(\\*) { left: 1px } ::view-transition-group(*) { left: 2px }");
        ComputedStyle root = styles.GetStyle(Root(styles));
        Assert.Equal("1px", styles.GetViewTransitionStyle(new(ViewTransitionPart.Group, "*"), root, "").GetPropertyValue("left"));
        Assert.Equal("2px", styles.GetViewTransitionStyle(Group, root, "").GetPropertyValue("left"));
    }

    [Fact]
    public void TheStyleInheritsFromTheGivenParent()
    {
        DocumentStyles styles = Styles("::view-transition-group(box) { animation-duration: 2s; color: red }");
        ComputedStyle group = styles.GetViewTransitionStyle(Group, styles.GetStyle(Root(styles)), "");
        ComputedStyle pair = styles.GetViewTransitionStyle(new(ViewTransitionPart.ImagePair, "box"), group, "animation-duration: inherit");
        Assert.Equal("2s", pair.GetPropertyValue("animation-duration"));
        Assert.Equal(group.GetPropertyValue("color"), pair.GetPropertyValue("color"));
    }

    [Fact]
    public void TheDocumentElementHasTheNameRoot()
    {
        Assert.Equal("root", Value(""));
        Assert.Equal("none", Value(":root { view-transition-name: none }"));

        static string Value(string css)
        {
            DocumentStyles styles = Styles(css);
            return styles.GetStyle(Root(styles)).GetPropertyValue("view-transition-name");
        }
    }

    [Theory]
    [InlineData(":active-view-transition", null, false)]
    [InlineData(":active-view-transition", "", true)]
    [InlineData(":active-view-transition-type(slide)", "", false)]
    [InlineData(":active-view-transition-type(fade, slide)", "slide", true)]
    [InlineData(":active-view-transition-type(slide)", "Slide", false)]
    public void TheActiveTransitionIsMatchedOnTheDocumentElement(string selector, string? types, bool matches)
    {
        var context = new StyleContext { ActiveViewTransitionTypes = types?.Split(' ', System.StringSplitOptions.RemoveEmptyEntries) };
        string css = "html" + selector + " p { color: rgb(1, 2, 3) } p" + selector + " { color: rgb(4, 5, 6) }";
        DocumentStyles styles = Styles(css);
        DocumentStyles changed = styles.WithContext(context);
        foreach (DocumentStyles s in new[] { changed, Styles(css, context) })
        {
            Node p = s.Document.Root.LastChild.LastChild.FirstChild;
            Assert.Equal(matches, s.GetStyle(p).GetPropertyValue("color") == "rgb(1, 2, 3)");
        }
    }
}
