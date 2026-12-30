using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// Content that a join moves out of its block keeps the text styles that block and those around it declared for it (observed in Chrome).
internal sealed partial class HostDom
{
    // In the order they are written.
    private static readonly string[] CarriedProperties =
    [
        "color", "font-family", "font-size", "font-style", "font-variant-caps", "font-weight", "letter-spacing",
        "text-align", "text-decoration-line", "text-indent", "text-transform", "word-spacing",
    ];

    // The property a declaration is carried as, or null.
    private static string? Carried(string name) => name switch
    {
        "text-decoration" => "text-decoration-line",
        "font-variant" => "font-variant-caps",
        _ => Array.IndexOf(CarriedProperties, name) >= 0 ? name : null,
    };

    private static bool SameValue(string a, string b) =>
        a.Equals(b, StringComparison.OrdinalIgnoreCase) || (EditingCommands.TryColor(a, out var x) && EditingCommands.TryColor(b, out var y) && x == y);

    private static void AddDeclared(MutableNode element, Dictionary<string, string> into)
    {
        var own = new Dictionary<string, string>(StringComparer.Ordinal);
        if (element.LocalName == "font")
        {
            if (element.GetAttribute("color") is { Length: > 0 } color)
            {
                own["color"] = color;
            }

            if (element.GetAttribute("face") is { Length: > 0 } face)
            {
                own["font-family"] = face;
            }
        }

        foreach ((string name, string value) in EditingCommands.Declarations(element))
        {
            if (Carried(name) is { } property)
            {
                own[property] = value;
            }
        }

        // An element nearer to the content wins.
        foreach ((string name, string value) in own)
        {
            into.TryAdd(name, value);
        }
    }

    // What content of `from` takes from the elements it is moved out of, and would not have in `to`.
    private List<(string Name, string Value)> CarriedStyle(MutableNode from, MutableNode to)
    {
        var left = new Dictionary<string, string>(StringComparer.Ordinal);
        for (MutableNode e = from; !e.IsNull && !e.Equals(Host) && !IsInclusiveAncestor(e, to); e = e.Parent)
        {
            AddDeclared(e, left);
        }

        var list = new List<(string, string)>();
        if (left.Count == 0)
        {
            return list;
        }

        var there = new Dictionary<string, string>(StringComparer.Ordinal);
        for (MutableNode e = to; !e.IsNull && IsElement(e); e = e.Parent)
        {
            AddDeclared(e, there);
        }

        foreach (string name in CarriedProperties)
        {
            if (left.TryGetValue(name, out string? value) && !(there.TryGetValue(name, out string? has) && SameValue(value, has)))
            {
                list.Add((name, value));
            }
        }

        return list;
    }

    // Wraps the moved nodes, from `first` up to `end`, in spans with the carried declarations that they do not make themselves.
    private void WriteCarried(List<(string Name, string Value)> carried, MutableNode first, MutableNode end)
    {
        if (carried.Count == 0)
        {
            return;
        }

        MutableNode span = default;
        string written = string.Empty;
        for (MutableNode n = first, next; !n.IsNull && !n.Equals(end); n = next)
        {
            next = n.NextSibling;
            var style = new System.Text.StringBuilder();
            if (IsText(n) ? n.Data.Length > 0 : IsElement(n) && !IsBr(n) && !IsAtomic(n) && !IsBlock(n))
            {
                var own = new Dictionary<string, string>(StringComparer.Ordinal);
                if (IsElement(n))
                {
                    AddDeclared(n, own);
                }

                foreach ((string name, string value) in carried)
                {
                    if (!own.ContainsKey(name))
                    {
                        style.Append(style.Length > 0 ? " " : string.Empty).Append(name).Append(": ").Append(value).Append(';');
                    }
                }
            }

            if (style.Length == 0)
            {
                span = default;
                continue;
            }

            string text = style.ToString();
            if (span.IsNull || text != written)
            {
                span = _doc.CreateElement("span");
                span.SetAttribute("style", text);
                n.Parent.InsertBefore(span, n);
                written = text;
            }

            span.AppendChild(n);
        }
    }
}
