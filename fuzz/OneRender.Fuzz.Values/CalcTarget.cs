using System;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Fuzz;

/// <summary>
/// Math in values, the way a page's style sheet reaches it: calculations, <c>calc-size()</c>, tree counting and counter math, through the
/// cascade, computed values, layout, animation, resolved values, specified text and support queries.
/// </summary>
internal static class CalcTarget
{
    private const int MaxValue = 1 << 14;

    private static readonly string[] Read =
    [
        "width", "height", "min-width", "max-width", "flex-basis", "line-height", "counter-reset", "counter-increment", "counter-set", "--v", "--len", "--pct",
    ];

    public static void Run(ReadOnlySpan<byte> input)
    {
        string[] lines = Encoding.UTF8.GetString(input).Split('\n', 5);

        // "~n" nests the value after it n times over, which a short input could not spell out.
        int first = 0, depth = 0;
        if (lines.Length > 1 && lines[0].StartsWith('~') && int.TryParse(lines[0].AsSpan(1), out depth))
        {
            first = 1;
        }

        string[] v = new string[4];
        for (int i = 0; i < v.Length; i++)
        {
            v[i] = first + i < lines.Length ? lines[first + i] : "auto";
        }

        for (int i = 0; i < Math.Clamp(depth, 0, 2000) && v[0].Length < MaxValue; i++)
        {
            v[0] = "calc-size(" + v[0] + ", size)";
        }

        foreach (string value in v)
        {
            ComponentValueList parsed = CssTree.ParseComponentValueList(value).Values;
            SpecifiedValueText.Serialize("width", parsed);
            DeclarationSupport.IsSupported("width", parsed);
            DeclarationSupport.IsSupported("flex-basis", parsed);
        }

        string css = "@property --len{syntax:'<length-percentage>';inherits:false;initial-value:0px}"
            + "@property --pct{syntax:'<percentage>';inherits:false;initial-value:0%}"
            + $"@keyframes k{{from{{width:{v[0]};height:{v[0]};flex-basis:{v[0]};--len:{v[0]};line-height:{v[2]}}}to{{width:{v[1]};height:{v[1]};flex-basis:{v[1]};--len:{v[1]}}}}}"
            + "#p{display:flex;flex-wrap:wrap;width:300px;interpolate-size:allow-keywords}"
            + $"#a{{--v:{v[2]};width:{v[3]};height:var(--v);min-width:{v[0]};max-width:{v[1]};flex-basis:{v[1]};--pct:{v[2]};"
            + $"counter-reset:c {v[2]};counter-increment:c {v[3]};counter-set:d {v[0]};"
            + "animation:k 1s linear -0.3s paused,k 2s -0.7s infinite;animation-composition:add,accumulate}"
            + "#a::before{content:counter(c) counters(d,'.')}"
            + $"#b{{width:{v[0]};height:{v[3]};animation:k 1s -0.5s 3 paused;animation-composition:accumulate}}"
            + $"@supports (width:{v[0]}){{#b{{color:red}}}}";

        var options = new HtmlPageOptions(FontProviders.ForCurrentThread()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 };
        InteractivePage page = InteractivePage.Create(
            "<style>" + css.Replace("</", "<\\/", StringComparison.Ordinal) + "</style><div id=p><div id=a>text</div><div id=b></div></div>", options);
        for (int step = 0; step < 2; step++)
        {
            foreach (string id in new[] { "a", "b" })
            {
                var node = page.Page.Document.GetElementById(id);
                if (node.IsNull)
                {
                    continue;
                }

                foreach (string property in Read)
                {
                    page.GetResolvedValue(node, property);
                }
            }

            page.Advance(1700);
        }
    }
}
