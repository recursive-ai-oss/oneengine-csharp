using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public class CanonicalValueTextTests
{
    private static string Text(string property, string css) => SpecifiedValueText.Serialize(property, CssTree.ParseComponentValueList(css).Values);

    [Theory]
    [InlineData("page", "AUTO", "auto")]
    [InlineData("view-transition-name", "maTch-element", "match-element")]
    [InlineData("view-transition-name", "Card", "Card")]
    [InlineData("view-transition-group", "Nearest", "nearest")]
    [InlineData("page", "Chapter", "Chapter")]
    [InlineData("paint-order", "fill stroke", "fill")]
    [InlineData("touch-action", "pan-y pan-x", "pan-x pan-y")]
    [InlineData("touch-action", "pinch-zoom pan-down pan-left", "pan-left pan-down pinch-zoom")]
    [InlineData("touch-action", "pan-x pan-y pinch-zoom", "manipulation")]
    [InlineData("touch-action", "pinch-zoom pan-y pan-x", "manipulation")]
    [InlineData("paint-order", "stroke fill markers", "stroke")]
    [InlineData("paint-order", "fill markers stroke", "fill markers")]
    [InlineData("paint-order", "markers stroke", "markers stroke")]
    [InlineData("paint-order", "fill stroke markers", "fill")]
    [InlineData("paint-order", "normal", "normal")]
    [InlineData("border", "green double thin", "thin double green")]
    [InlineData("column-rule", "currentcolor hidden medium", "hidden")]
    [InlineData("flex-flow", "wrap row-reverse", "row-reverse wrap")]
    [InlineData("flex", "6px 4", "4 1 6px")]
    [InlineData("text-wrap", "wrap balance", "balance")]
    [InlineData("white-space", "nowrap preserve", "pre")]
    [InlineData("display", "list-item flow-root", "flow-root list-item")]
    [InlineData("text-decoration-line", "line-through underline", "underline line-through")]
    [InlineData("rotate", "0 1 0 400grad", "y 400grad")]
    [InlineData("rotate", "calc(sign(1em - 1px) * 2) 1 1 2deg", "calc(2 * sign(1em - 1px)) 1 1 2deg")]
    [InlineData("scale", "100% 100% 1", "1")]
    [InlineData("shape-image-threshold", "50%", "0.5")]
    [InlineData("opacity", "50%", "0.5")]
    [InlineData("fill-opacity", "-100%", "-1")]
    [InlineData("opacity", "calc(25% * 2)", "calc(50%)")]
    [InlineData("aspect-ratio", "16 auto", "auto 16 / 1")]
    [InlineData("animation-range", "entry 0% exit 100%", "entry exit")]
    [InlineData("animation-range", "entry calc(10% - 10%) entry calc(50% + 50%)", "entry")]
    [InlineData("timeline-trigger-activation-range-start", "COVER 100%", "cover 100%")]
    [InlineData("timeline-trigger-active-range-end", "COVER 100%", "cover")]
    [InlineData("scroll-timeline", "none block", "none")]
    [InlineData("scroll-timeline", "--a inline, --b block, --c y", "--a inline, --b, --c y")]
    [InlineData("scroll-timeline", @"--a\,b inline, --c", @"--a\,b inline, --c")]
    [InlineData("view-timeline", "--a block auto auto", "--a")]
    [InlineData("view-timeline", "--a 1px 2px inline", "--a inline 1px 2px")]
    [InlineData("view-timeline", "--a block 1px 1px", "--a 1px")]
    [InlineData("view-timeline-inset", "1px 1px, 2px 3px, auto auto", "1px, 2px 3px, auto")]
    [InlineData("timeline-trigger-source", "scroll(block)", "scroll()")]
    [InlineData("timeline-trigger-source", "scroll(y root)", "scroll(root y)")]
    [InlineData("timeline-trigger-source", "scroll(self block)", "scroll(self)")]
    [InlineData("timeline-trigger-source", "view(1px 2px y)", "view(y 1px 2px)")]
    [InlineData("timeline-trigger-source", "view(auto auto)", "view()")]
    [InlineData("animation-timeline", "scroll(nearest inline)", "scroll(inline)")]
    [InlineData("timeline-trigger-source", "view(auto calc(1% + 1px))", "view(auto calc(1% + 1px))")]
    [InlineData("timeline-trigger-name", "none, none", "none, none")]
    [InlineData("transition", "1s -3s cubic-bezier(0, -2, 1, 3) top", "top 1s cubic-bezier(0, -2, 1, 3) -3s")]
    [InlineData("animation", "anim paused both reverse 4 1s -3s", "1s -3s 4 reverse both paused anim")]
    [InlineData("animation-timing-function", "steps(1, end)", "steps(1)")]
    [InlineData("animation-timing-function", "linear(0% 0, 100% 1)", "linear(0 0%, 1 100%)")]
    [InlineData("grid-area", "auto / auto / auto", "auto")]
    [InlineData("grid-row", "2 i / auto", "2 i")]
    [InlineData("counter-increment", "chapter", "chapter 1")]
    [InlineData("content", "counter(a, decimal)", "counter(a)")]
    [InlineData("grid-template-areas", "\"  a  \t  b  \"", "\"a b\"")]
    [InlineData("grid-template", "[] 10px [] / [] auto []", "10px / auto")]
    [InlineData("font", "normal normal bold 12px/normal serif", "bold 12px serif")]
    [InlineData("offset", "none 30deg reverse", "none reverse 30deg")]
    [InlineData("shape-outside", "polygon(nonzero, 1px 2px, 3em 4em)", "polygon(1px 2px, 3em 4em)")]
    [InlineData("shape-outside", "circle(closest-side at bottom 10% right 20%)", "circle(at right 20% bottom 10%)")]
    [InlineData("clip-path", "path(nonzero, 'M10,10h80v80z')", "path(\"M 10 10 h 80 v 80 Z\")")]
    [InlineData("offset-path", "ray(at 10px 10px 0deg closest-side contain)", "ray(0deg contain at 10px 10px)")]
    [InlineData("transform", "scale(250%)", "scale(2.5)")]
    [InlineData("color", "color(srgb 10% 10% 10% / 1)", "color(srgb 0.1 0.1 0.1)")]
    [InlineData("margin-top", "clamp(none, 2px, 3em)", "min(2px, 3em)")]
    [InlineData("width", "calc(10px - 0.5em)", "calc(-0.5em + 10px)")]
    [InlineData("margin-trim", "block-end block-start", "block")]
    [InlineData("clip-path", "inset(10px 10px 10px 10px round 5px / 5px)", "inset(10px round 5px)")]
    [InlineData("clip-path", "inset(1px 2px 1px 2px round 0px)", "inset(1px 2px)")]
    [InlineData("width", "calc(sign(1em - 1px) * 5px)", "calc(5px * sign(1em - 1px))")]
    [InlineData("padding-block-start", "0", "0px")]
    [InlineData("border", "var(--a) solid", "var(--a) solid")]
    [InlineData("rotate", "0 1 0 0deg", "0 1 0 0deg")]
    [InlineData("flex", "inherit", "inherit")]
    [InlineData("counter-reset", "initial", "initial")]
    [InlineData("width", "min(1%, 2%)", "min(1%, 2%)")]
    [InlineData("transition-delay", "calc(min(0.6s, 700ms) - 500ms)", "calc(0.1s)")]
    [InlineData("grid-template-columns", "subgrid [a] [b]", "subgrid [a] [b]")]
    [InlineData("color", "color-mix(in hsl, hsl(180 0% 50%), red)", "color-mix(in hsl, hsl(180 0% 50%), red)")]
    [InlineData("color", "color-mix(in hsl, hsl(120deg 20% none), 70% red)", "color-mix(in hsl, hsl(120 20% none) 30%, red 70%)")]
    [InlineData("color", "color-mix(in oklab, red 50%, blue)", "color-mix(red, blue)")]
    [InlineData("color", "color-mix(in srgb, red calc(20%), blue)", "color-mix(in srgb, red calc(20%), blue)")]
    [InlineData("color", "rgb(from rgb(20%, 40%, 60%, 80%) r g b / alpha)", "rgb(from rgba(51, 102, 153, 0.8) r g b / alpha)")]
    [InlineData("color", "rgb(calc(infinity), 0, 0)", "rgb(255, 0, 0)")]
    [InlineData("color", "color-mix(in hsl, hsl(none 50% 50%), red)", "color-mix(in hsl, hsl(none 50% 50%), red)")]
    [InlineData("color", "hsl(from hsl(180 0 50%) h s l)", "hsl(from hsl(180 0 50%) h s l)")]
    public void Canonical(string property, string input, string expected) => Assert.Equal(expected, Text(property, input));

    private static readonly string[] s_properties =
    [
        "animation", "animation-name", "animation-range", "aspect-ratio", "background", "background-image", "background-position", "border",
        "border-image-slice", "border-radius", "clip-path", "color", "columns", "container", "content", "counter-reset", "display", "flex", "font",
        "font-language-override", "grid", "grid-area", "grid-template", "grid-template-areas", "list-style", "offset", "offset-path", "rotate",
        "scale", "text-decoration", "transition", "white-space",
    ];

    private static readonly string[] s_pieces =
    [
        "0", "1", "-1", "50%", "10px", "1s", "45deg", "auto", "none", "normal", "at", "/", ",", " ", "\"", "'a'", "[", "]", "(", ")", "url(x)", "calc(",
        "var(--x)", "circle(", "ellipse(", "polygon(", "path(", "shape(", "ray(", "linear(", "steps(", "repeat(", "counter(", "symbols(", "image-set(",
        "palette-mix(", "radial-gradient(", "color(", "rgb(", "scale(", "span", "top", "left", "round", "arc", "rotate", "M", "z", "\\",
    ];

    [Fact]
    public void Arbitrary_values_do_not_throw()
    {
        var random = new Random(1);
        var sb = new StringBuilder();
        for (int n = 0; n < 40_000; n++)
        {
            sb.Clear();
            int length = random.Next(1, 12);
            for (int i = 0; i < length; i++)
            {
                sb.Append(s_pieces[random.Next(s_pieces.Length)]);
                if (random.Next(2) == 0)
                {
                    sb.Append(' ');
                }
            }

            _ = Text(s_properties[n % s_properties.Length], sb.ToString());
        }
    }

    [Theory]
    [InlineData("animation-timing-function", "steps(")]
    [InlineData("clip-path", "circle(")]
    [InlineData("background-image", "radial-gradient(")]
    [InlineData("content", "counter(")]
    public void Deep_nesting_is_bounded(string property, string open)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 2_000; i++)
        {
            sb.Append(open);
        }

        Assert.NotNull(Text(property, sb.ToString()));
    }

    // CSS View Transitions 1 section 2.1: both take a <custom-ident>, which "default" is not (CSS Values 4 section 4.2).
    [Theory]
    [InlineData("view-transition-name", "default")]
    [InlineData("view-transition-group", "default")]
    [InlineData("view-transition-group", "foo none")]
    public void ViewTransitionNamesRejectReservedWords(string property, string value) =>
        Assert.False(DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));
}
