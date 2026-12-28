using System;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneRender.Fuzz;

/// <summary>
/// SVG animation elements on hostile attributes. Bytes pick the elements and the attributes of each from small vocabularies and splice
/// raw text into them; the page is then ticked and sought through times that include huge and non-finite ones, begun and ended by
/// script and clicked. Nothing may throw.
/// </summary>
internal static class SmilTarget
{
    private static readonly string[] Elements = ["animate", "set", "animateTransform", "animateMotion"];

    private static readonly string[] Attributes =
    [
        "begin", "end", "dur", "repeatCount", "repeatDur", "min", "max", "restart", "fill", "attributeName", "attributeType", "from",
        "to", "by", "values", "keyTimes", "keySplines", "keyPoints", "calcMode", "additive", "accumulate", "path", "rotate", "type", "href",
    ];

    private static readonly string[] Words =
    [
        "0s", "1ms", "1e300", "0.000001s", "indefinite", "a0.begin", "a1.end+1s", "a0.repeat(2)", "click", "accessKey(x)", ";", "sum", "always", "never",
        "freeze", "width", "d", "fill", "transform", "points", "viewBox", "stroke-dasharray", "rotate", "scale", "discrete", "paced", "spline",
        "0 0 1 1", "0;1", "M0 0 L9 9 A1 1 0 1 1 2 2Z", "currentColor", "inherit", "red", "50%", "2em", "calc(1px)", "auto", "#a0", "#r", "-",
        "1e308 1e308", " ", "+", "\\.",
    ];

    public static void Run(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return;
        }

        var body = new StringBuilder("<svg id=s><g id=g><rect id=r width=10 height=10 fill=blue>");
        int at = 0, count = 1 + (data[0] % 5);
        for (int e = 0; e < count && at < data.Length; e++)
        {
            string name = Elements[data[at++] % Elements.Length];
            body.Append('<').Append(name).Append(" id=a").Append(e);
            int attributes = at < data.Length ? data[at++] % 8 : 0;
            for (int a = 0; a < attributes && at < data.Length; a++)
            {
                body.Append(' ').Append(Attributes[data[at++] % Attributes.Length]).Append("=\"");
                int words = at < data.Length ? data[at++] % 5 : 0;
                for (int w = 0; w < words && at < data.Length; w++)
                {
                    int b = data[at++];
                    if (b < 200)
                    {
                        body.Append(Words[b % Words.Length]);
                    }
                    else
                    {
                        int take = Math.Min(b - 199, data.Length - at);
                        body.Append(Encoding.UTF8.GetString(data.Slice(at, take)).Replace("\"", "", StringComparison.Ordinal).Replace("&", "", StringComparison.Ordinal));
                        at += take;
                    }
                }

                body.Append('"');
            }

            body.Append("></").Append(name).Append('>');
        }

        body.Append("</rect><path id=p d='M0 0H9' transform='scale(2)'/></g></svg>");
        InteractivePage p = InteractivePage.Create(body.ToString(), new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        Node Id(string id) => p.Page.Document.GetElementById(id);
        double[] times = [0, 0.001, 1, 2.5, 1e9, 1e300, -5, double.NaN, double.PositiveInfinity, 3, 0.5];
        foreach (double t in times)
        {
            p.SetSvgCurrentTime(Id("s"), t);
            p.Advance(t * 1000);
            Node target = Id("r");
            if (!target.IsNull)
            {
                p.GetAnimatedValue(target, "fill");
                p.GetSvgAnimatedAttribute(target, "width");
                p.GetSvgMotionTransform(target);
                if (data[1] % 2 == 0)
                {
                    p.Events.Dispatch(new DomEvent("click", bubbles: true), target);
                }
            }

            Node first = Id("a0");
            if (!first.IsNull)
            {
                if (data[2] % 2 == 0)
                {
                    p.BeginSvgElement(first, data[3] - 128);
                }
                else
                {
                    p.EndSvgElement(first, data[3] - 128);
                }

                p.TryGetSvgStartTime(Id("a0"), out _);
            }
        }
    }
}
