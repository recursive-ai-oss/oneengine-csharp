using System;
using System.Collections.Generic;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Css;
using Xunit;
using ComputedStyle = RecursiveAI.OneHtml.Css.ComputedStyle;
using EngineStyle = RecursiveAI.OneEngine.ComputedStyle;

namespace RecursiveAI.OneHtml.Tests.Style;

public class TypedStyleTests
{
    private static ComputedStyle Styled(string parent, string child)
    {
        DocumentStyles s = CascadeTests.Styles("<!doctype html><div style='" + parent + "'><div id=x style='" + child + "'></div></div>");
        return s.GetStyle(s.Document.GetElementById("x"));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("", "color:red;visibility:hidden;font-size:2em;line-height:1.5;letter-spacing:.1em;word-spacing:3px")]
    [InlineData("font-size:20px;color:#123456;text-align:center", "font-size:150%;line-height:2em;text-indent:1em hanging")]
    [InlineData("font:italic 700 24px/30px Arial, \"My Font\", serif", "font-weight:bolder;font-size:larger;font-stretch:condensed")]
    [InlineData("--c: rgb(1 2 3); --n: 3", "color:var(--c);orphans:var(--n);widows:calc(1 + 2);tab-size:4")]
    [InlineData("color:green;direction:rtl;writing-mode:vertical-rl", "color:currentcolor;direction:inherit;writing-mode:initial;text-orientation:upright")]
    [InlineData("white-space:pre-wrap", "word-break:break-all;overflow-wrap:anywhere;line-break:strict;hyphens:auto;text-transform:uppercase full-width")]
    [InlineData("", "list-style-type:square;list-style-position:inside;quotes:\"<\" \">\";border-collapse:collapse;border-spacing:1em 2px;caption-side:bottom;empty-cells:hide")]
    [InlineData("color-scheme:dark", "accent-color:red;caret-color:auto;scrollbar-color:red blue;color:CanvasText")]
    [InlineData("", "text-shadow:1px 2px 3px red, 4px 5px;cursor:pointer;pointer-events:none;image-rendering:pixelated;text-combine-upright:all")]
    [InlineData("font-size:10px", "text-emphasis-style:open dot;text-emphasis-color:red;text-emphasis-position:under left;-webkit-text-fill-color:blue;ruby-position:under;text-underline-offset:2em;text-underline-position:under")]
    [InlineData("", "font-variant-caps:small-caps;font-variant-numeric:tabular-nums;font-feature-settings:\"liga\" 0;font-variation-settings:\"wght\" 500;font-kerning:none;font-synthesis-weight:none;font-size-adjust:0.5;font-optical-sizing:none")]
    [InlineData("", "math-depth:2;math-style:compact;hanging-punctuation:first last;text-autospace:no-autospace;text-box-edge:cap text;word-space-transform:space;font-language-override:\"TRK\";hyphenate-character:\"~\";font-palette:dark")]
    public void Typed_values_are_the_computed_values(string parent, string child)
    {
        ComputedStyle style = Styled(parent, child);
        var different = new List<string>();
        foreach (StyleProperty p in StyleProperties.All)
        {
            string typed = style.TypedValues.GetPropertyValue(p.Name)!, untyped = style.GetComputedValue(p.Name);
            // Where the untyped value is not the computed one: lengths left relative and family names unquoted.
            bool known = (p.Name == "text-indent" && untyped.Contains("em", StringComparison.Ordinal))
                || (p.Name == "font-family" && typed.Replace("\"", "") == untyped.Replace("\"", ""));
            if (typed != untyped && !known)
            {
                different.Add($"{p.Name}: typed [{typed}] untyped [{untyped}]");
            }
        }

        Assert.True(different.Count == 0, string.Join("\n", different));
    }

    [Fact]
    public void Unchanged_groups_are_shared_and_a_change_says_what_it_dirties()
    {
        var table = new StyleTable();
        var builder = new StyleBuilder();
        var environment = new StyleEnvironment();
        EngineStyle parent = Build(builder, environment, "color:red");
        EngineStyle same = Build(builder, environment, "color:red");
        StyleId a = table.Intern(parent);
        table.AddRef(a);
        Assert.Equal(a, table.Intern(same));
        Assert.Same(table[a].Text, table[table.Intern(same)].Text);

        EngineStyle blue = Build(builder, environment, "color:blue");
        Assert.Same(parent.Inherited, blue.Inherited);
        Assert.Equal(Dirt.Paint, EngineStyle.Difference(parent, blue));
        Assert.Equal(Dirt.None, EngineStyle.Difference(parent, same));

        table.Release(a);
        Assert.Equal(0, table.Count);
    }

    private static EngineStyle Build(StyleBuilder builder, StyleEnvironment environment, string declaration)
    {
        builder.Start(EngineStyle.Initial, false, environment);
        string[] pair = declaration.Split(':');
        Assert.True(builder.Declare(StyleProperties.Find(pair[0])!, CssTree.ParseComponentValueList(pair[1]).Values));
        return builder.Build();
    }
}
