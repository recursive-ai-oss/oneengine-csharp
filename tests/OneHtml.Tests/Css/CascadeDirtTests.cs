using System.Collections.Generic;
using OneRender.Style;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>
/// The dirt a change of style leaves, against a table of what a change of each property can ask for. A node laid out again is painted
/// again, and boxes made again are laid out: the two sides are compared with that filled in.
/// </summary>
public sealed class CascadeDirtTests
{
    private const Dirt None = Dirt.None;
    private const Dirt Paint = Dirt.Paint;
    private const Dirt Layout = Dirt.Layout;
    private const Dirt Boxes = Dirt.Boxes;
    private const Dirt Access = Dirt.Accessibility;

    // Property, two values, and the most a change between them may leave.
    private static readonly (string Name, string From, string To, Dirt Most)[] s_properties =
    [
        ("width", "10px", "20px", Layout), ("height", "10px", "20px", Layout), ("min-width", "1px", "2px", Layout), ("min-height", "1px", "2px", Layout),
        ("max-width", "10px", "20px", Layout), ("max-height", "10px", "20px", Layout), ("margin-top", "1px", "2px", Layout), ("margin-right", "1px", "2px", Layout),
        ("margin-bottom", "1px", "2px", Layout), ("margin-left", "1px", "2px", Layout), ("padding-top", "1px", "2px", Layout), ("padding-right", "1px", "2px", Layout),
        ("padding-bottom", "1px", "2px", Layout), ("padding-left", "1px", "2px", Layout), ("top", "1px", "2px", Layout), ("right", "1px", "2px", Layout),
        ("bottom", "1px", "2px", Layout), ("left", "1px", "2px", Layout),
        ("border-top-width", "1px", "2px", Layout), ("border-right-width", "1px", "2px", Layout), ("border-bottom-width", "1px", "2px", Layout), ("border-left-width", "1px", "2px", Layout),
        ("border-top-style", "solid", "dashed", Layout), ("border-right-style", "solid", "dashed", Layout), ("border-bottom-style", "solid", "dashed", Layout), ("border-left-style", "solid", "dashed", Layout),
        ("box-sizing", "content-box", "border-box", Layout), ("clear", "none", "both", Layout), ("aspect-ratio", "auto", "2", Layout),
        ("border-collapse", "separate", "collapse", Layout), ("caption-side", "top", "bottom", Layout), ("direction", "ltr", "rtl", Layout),
        ("text-orientation", "mixed", "upright", Layout), ("image-orientation", "from-image", "none", Layout), ("text-combine-upright", "none", "all", Layout),
        ("border-spacing", "1px", "2px", Layout), ("line-height", "1", "2", Layout), ("text-align", "left", "right", Layout), ("text-align-last", "auto", "center", Layout),
        ("text-justify", "auto", "none", Layout), ("text-indent", "1px", "2px", Layout), ("text-wrap-mode", "wrap", "nowrap", Layout),
        ("text-wrap-style", "auto", "balance", Layout), ("word-break", "normal", "break-all", Layout), ("overflow-wrap", "normal", "anywhere", Layout),
        ("line-break", "auto", "strict", Layout), ("hyphens", "manual", "auto", Layout), ("tab-size", "2", "4", Layout), ("ruby-align", "space-around", "center", Layout),
        ("ruby-position", "over", "under", Layout), ("text-autospace", "normal", "no-autospace", Layout), ("text-spacing-trim", "normal", "space-all", Layout),
        ("hanging-punctuation", "none", "first", Layout), ("letter-spacing", "1px", "2px", Layout), ("word-spacing", "1px", "2px", Layout),
        ("hyphenate-character", "auto", "'='", Layout), ("font-variant-ligatures", "normal", "none", Layout), ("font-variant-caps", "normal", "small-caps", Layout),
        ("font-variant-numeric", "normal", "tabular-nums", Layout), ("font-variant-east-asian", "normal", "ruby", Layout),
        ("font-variant-position", "normal", "super", Layout), ("font-feature-settings", "normal", "'smcp'", Layout), ("font-language-override", "normal", "'TRK'", Layout),
        ("position", "static", "relative", Boxes), ("float", "none", "left", Boxes), ("display", "block", "flex", Boxes), ("overflow-x", "visible", "hidden", Boxes),
        ("overflow-y", "visible", "hidden", Boxes), ("writing-mode", "horizontal-tb", "vertical-rl", Boxes), ("white-space-collapse", "collapse", "preserve", Boxes),
        ("list-style-position", "outside", "inside", Boxes), ("list-style-type", "disc", "square", Boxes), ("quotes", "'a' 'b'", "'c' 'd'", Boxes),
        ("z-index", "1", "2", Paint), ("empty-cells", "show", "hide", Paint), ("image-rendering", "auto", "pixelated", Paint),
        ("forced-color-adjust", "auto", "none", Paint), ("color-scheme", "light", "dark", Paint),
        ("scrollbar-color", "auto", "red blue", Paint), ("color", "red", "blue", Paint), ("text-shadow", "none", "1px 1px red", Paint),
        ("font-palette", "normal", "light", Paint), ("text-underline-offset", "1px", "2px", Paint), ("text-underline-position", "auto", "under", Paint),
        ("text-decoration-skip-ink", "auto", "none", Paint), ("text-emphasis-color", "red", "blue", Paint), ("-webkit-text-fill-color", "red", "blue", Paint),
        ("accent-color", "red", "blue", Paint), ("caret-color", "red", "blue", Paint),
        ("visibility", "visible", "hidden", Paint | Access), ("pointer-events", "auto", "none", None), ("cursor", "auto", "pointer", None),
        ("interactivity", "auto", "inert", Access),
        ("font-family", "serif", "monospace", Layout), ("font-size", "10px", "20px", Layout), ("font-weight", "400", "700", Layout),
        ("font-style", "normal", "italic", Layout), ("font-stretch", "normal", "condensed", Layout), ("text-transform", "none", "uppercase", Layout),
        ("font-kerning", "auto", "none", Layout), ("font-synthesis-style", "auto", "none", Layout), ("font-synthesis-position", "auto", "none", Layout),
        ("font-optical-sizing", "auto", "none", Layout), ("font-variation-settings", "normal", "'wght' 500", Layout), ("font-size-adjust", "none", "0.5", Layout),
        ("text-emphasis-style", "none", "dot", Layout), ("math-depth", "0", "2", Layout), ("math-style", "normal", "compact", Layout),
    ];

    private static Dirt Filled(Dirt dirt)
    {
        if ((dirt & Dirt.Boxes) != 0)
        {
            dirt |= Dirt.Layout;
        }

        return (dirt & Dirt.Layout) != 0 ? dirt | Dirt.Paint : dirt;
    }

    [Fact]
    public void No_property_leaves_more_than_the_table_says()
    {
        var wrong = new List<string>();
        foreach ((string name, string from, string to, Dirt most) in s_properties)
        {
            MutableDocument doc = MutableDocument.Parse(
                $"<!doctype html><style>#a{{{name}:{from};border-style:solid}} #a.on{{{name}:{to}}}</style><body><div id=a>a</div>");
            using var engine = new CascadeStyleEngine(doc);
            MutableNode a = doc.DocumentElement.GetElementById("a");
            ComputedValues before = doc.Store.Styles[engine.EnsureStyle(a.Slot)];
            a.SetAttribute("class", "on");
            ComputedValues after = doc.Store.Styles[engine.EnsureStyle(a.Slot)];
            Dirt dirt = ComputedValues.Difference(in before, in after);
            if ((Filled(dirt) & ~Filled(most)) != 0 || (most != None && dirt == None))
            {
                wrong.Add($"{name}: {dirt}, at most {most}");
            }
        }

        Assert.Equal([], wrong);
    }
}
