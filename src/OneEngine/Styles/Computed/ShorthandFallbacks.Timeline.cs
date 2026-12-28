using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

internal static partial class ShorthandFallbacks
{
    // scroll-timeline: [ <name> <axis>? ]#; view-timeline: [ <name> [ <axis> || <inset>{1,2} ]? ]# (Scroll-driven Animations 1 sections 2.3.3
    // and 3.4.5). What each longhand holds is checked when it is computed.
    private static bool ExpandTimeline(bool view, ComponentValueList value, List<(PropertyId Id, ComponentValueList Value)> output)
    {
        var names = new System.Text.StringBuilder();
        var axes = new System.Text.StringBuilder();
        var insets = new System.Text.StringBuilder();
        string? name = null, axis = null;
        var inset = new List<string>(2);
        bool ended = false;

        // Takes the finished item into the three lists.
        bool Close()
        {
            if (name is null)
            {
                return false;
            }

            string comma = names.Length == 0 ? string.Empty : ", ";
            names.Append(comma).Append(name);
            axes.Append(comma).Append(axis ?? "block");
            insets.Append(comma).Append(inset.Count == 0 ? "auto" : string.Join(' ', inset));
            name = axis = null;
            inset.Clear();
            return true;
        }

        foreach (ComponentValue part in value)
        {
            if (part.Kind == ComponentValueKind.Token && part.Token.Kind == CssTokenKind.Whitespace)
            {
                continue;
            }

            if (part.Kind == ComponentValueKind.Token && part.Token.Kind == CssTokenKind.Comma)
            {
                ended = true;
                if (!Close())
                {
                    return false;
                }

                continue;
            }

            ended = false;
            string text = part.Kind == ComponentValueKind.Function ? part.Token.Value + "(" + part.Children.Raw.ToString() + ")" : part.Raw.ToString();
            if (name is null)
            {
                name = text;
            }
            else if (axis is null && (text.Equals("block", StringComparison.OrdinalIgnoreCase) || text.Equals("inline", StringComparison.OrdinalIgnoreCase)
                || text.Equals("x", StringComparison.OrdinalIgnoreCase) || text.Equals("y", StringComparison.OrdinalIgnoreCase)))
            {
                axis = text;
            }
            else if (view && inset.Count < 2)
            {
                inset.Add(text);
            }
            else
            {
                return false;
            }
        }

        if (ended || !Close())
        {
            return false;
        }

        output.Add((view ? PropertyId.ViewTimelineName : PropertyId.ScrollTimelineName, CssTree.ParseComponentValueList(names.ToString()).Values));
        output.Add((view ? PropertyId.ViewTimelineAxis : PropertyId.ScrollTimelineAxis, CssTree.ParseComponentValueList(axes.ToString()).Values));
        if (view)
        {
            output.Add((PropertyId.ViewTimelineInset, CssTree.ParseComponentValueList(insets.ToString()).Values));
        }

        return true;
    }
}
