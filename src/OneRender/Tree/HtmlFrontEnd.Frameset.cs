using System.Collections.Generic;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

public sealed partial class HtmlFrontEnd
{
    // The columns or rows of one frameset are bounded, so the rectangles a frameset makes are too.
    private const int MaxFrameTracks = 256;

    // Every child reads its frameset's lists and counts the siblings before it, so both are bounded to keep a long page linear.
    private const int MaxFrameListLength = 4096;
    private const int MaxFrameChildren = 4096;

    // Chrome 156 draws 6px between the frames of a frameset that has borders and no border attribute.
    private const int DefaultFrameBorder = 6;

    private static bool IsFramesetPart(LayoutNode element, string tag) =>
        tag is "frameset" or "frame" || (element.Parent is { IsNull: false, LocalName: "frameset" });

    // HTML Standard §16.3 and rendering §15.6 (frames and framesets): a frameset is a surface the size of the viewport cut into a grid of
    // rectangles, one for each frame or frameset child in order. It is laid out as a grid whose tracks are the parsed cols and rows lists;
    // layout turns them into pixels (BlockLayoutEngine.FramesetTracks) once the surface size is known.
    private void ApplyFramesetHints(LayoutNode element, int idx, string tag)
    {
        LayoutNode parent = element.Parent;
        bool inFrameset = !parent.IsNull && parent.LocalName == "frameset";
        ComputedValues v = _tree.Styles[_tree.StyleOf(idx)];
        if (inFrameset && (tag is not ("frame" or "frameset") || !HasRectangle(element, parent)))
        {
            v.Display = DisplayType.None;
        }
        else if (tag == "frameset")
        {
            v.Display = new DisplayType(OuterDisplay.Block, InnerDisplay.Grid);
            v.GridTemplateColumns = FrameTracks(element.GetAttribute("cols"));
            v.GridTemplateRows = FrameTracks(element.GetAttribute("rows"));
            int border = FrameBorderWidth(element);
            v.ColumnGap = v.RowGap = new Length(LengthKind.Px, border);
            v.OverflowX = v.OverflowY = OverflowKind.Hidden;
            // The colour is that of the borders between frames, so a frameset that has none is not painted at all (observed in Chrome 156).
            if (border > 0 && HoldsFrames(element))
            {
                v.BackgroundColor = FrameBorderColor(element);
            }

            if (inFrameset)
            {
                v.Width = v.Height = new Length(LengthKind.Percent, 100);
            }
            else
            {
                v.Position = PositionKind.Fixed;
                v.Top = v.Right = v.Bottom = v.Left = new Length(LengthKind.Px, 0);
            }
        }
        else if (inFrameset && tag == "frame")
        {
            v.Display = DisplayType.Block;
            v.Width = v.Height = new Length(LengthKind.Percent, 100);
        }
        else
        {
            // A frame outside a frameset is not rendered.
            v.Display = DisplayType.None;
        }

        _tree.ReplaceStyle(idx, _tree.Styles.Derive(_tree.StyleOf(idx), in v));
    }

    private static bool HoldsFrames(LayoutNode frameset)
    {
        int walked = 0;
        for (LayoutNode c = frameset.FirstChild; !c.IsNull && walked < MaxFrameChildren; c = c.NextSibling, walked++)
        {
            if (c.LocalName is "frame" or "frameset")
            {
                return true;
            }
        }

        return false;
    }

    // The frame and frameset children that get a rectangle, found once for each frameset: counting the siblings before every child would
    // read the lists and walk the children once per child. The children and the lists can differ with a new cascade, so it is forgotten then.
    private readonly HashSet<LayoutNode> _frameCells = [];
    private readonly HashSet<LayoutNode> _countedFramesets = [];

    private void ForgetFrameCells()
    {
        _frameCells.Clear();
        _countedFramesets.Clear();
    }

    private bool HasRectangle(LayoutNode element, LayoutNode frameset)
    {
        if (_countedFramesets.Add(frameset))
        {
            int cells = FrameTracks(frameset.GetAttribute("cols")).Head.Length * FrameTracks(frameset.GetAttribute("rows")).Head.Length;
            int walked = 0;
            for (LayoutNode c = frameset.FirstChild; !c.IsNull && cells > 0 && walked < MaxFrameChildren; c = c.NextSibling, walked++)
            {
                if (c.LocalName is "frame" or "frameset")
                {
                    _frameCells.Add(c);
                    cells--;
                }
            }
        }

        return _frameCells.Contains(element);
    }

    // The frameborder, border and bordercolor attributes of a frameset are inherited by the framesets inside it.
    private static string? InheritedFrameAttribute(LayoutNode element, string name)
    {
        for (LayoutNode e = element; !e.IsNull && e.LocalName == "frameset"; e = e.Parent)
        {
            if (e.GetAttribute(name) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    private static int FrameBorderWidth(LayoutNode frameset)
    {
        if (InheritedFrameAttribute(frameset, "frameborder")?.Trim() is { } f && (f == "0" || f.Equals("no", StringComparison.OrdinalIgnoreCase)))
        {
            return 0;
        }

        return InheritedFrameAttribute(frameset, "border") is { } b && ParseNonNegative(b, -1) is int n and >= 0 ? Math.Min(n, 1000) : DefaultFrameBorder;
    }

    private static ColorValue FrameBorderColor(LayoutNode frameset) =>
        InheritedFrameAttribute(frameset, "bordercolor") is { } value && PresentationalHints.TryLegacyColor(value, out string css)
        && CssColor.TryParse(CssTree.ParseComponentValueList(css).Values, out CssColor color, ColorParseOptions.Default)
            ? SvgSerializer.ToColorValue(in color, false) : Rgba(128, 128, 128);

    // HTML Standard §2.3.4.6 (lists of dimensions): a number with a unit of absolute, percentage or relative, held as px, % and fr tracks.
    private static GridTrackList FrameTracks(string? list)
    {
        ReadOnlySpan<char> rest = list;
        rest = rest[..Math.Min(rest.Length, MaxFrameListLength)];
        if (rest.EndsWith(','))
        {
            rest = rest[..^1];
        }

        var tracks = new List<GridTrackSize>();
        while (!rest.IsEmpty && tracks.Count < MaxFrameTracks)
        {
            int comma = rest.IndexOf(',');
            ReadOnlySpan<char> item = comma < 0 ? rest : rest[..comma];
            rest = comma < 0 ? default : rest[(comma + 1)..];
            int i = 0;
            double number = 0;
            while (i < item.Length && char.IsWhiteSpace(item[i]))
            {
                i++;
            }

            for (; i < item.Length && char.IsAsciiDigit(item[i]); i++)
            {
                number = Math.Min((number * 10) + (item[i] - '0'), 1e12);
            }

            if (i < item.Length && item[i] == '.')
            {
                double place = 0.1;
                for (i++; i < item.Length && (char.IsAsciiDigit(item[i]) || char.IsWhiteSpace(item[i])); i++)
                {
                    if (char.IsAsciiDigit(item[i]))
                    {
                        number += (item[i] - '0') * place;
                        place /= 10;
                    }
                }
            }

            while (i < item.Length && char.IsWhiteSpace(item[i]))
            {
                i++;
            }

            char unit = i < item.Length ? item[i] : ' ';
            GridBreadth breadth = unit == '*' ? new GridBreadth(GridBreadthKind.Flex, default, number == 0 ? 1 : number)
                : new GridBreadth(GridBreadthKind.Length, new Length(unit == '%' ? LengthKind.Percent : LengthKind.Px, number), 0);
            tracks.Add(new GridTrackSize(breadth, breadth));
        }

        if (tracks.Count == 0)
        {
            var whole = new GridBreadth(GridBreadthKind.Flex, default, 1);
            tracks.Add(new GridTrackSize(whole, whole));
        }

        return new GridTrackList(false, [.. tracks], new string[]?[tracks.Count + 1], [], GridTrackList.NoNames, false, [], GridTrackList.NoNames);
    }
}
