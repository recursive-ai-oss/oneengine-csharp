using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

// Interpolation of the list-valued and structured properties: background and mask position and size, aspect-ratio, grid track lists.
internal static partial class PropertyAnimator
{
    /// <summary>The most entries a repeatable list grows to when two lists of different lengths are interpolated (the least common multiple).</summary>
    private const int MaxListLength = 64;

    private static PositionAxis[] AxesOf(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.BackgroundPositionX => v.Background.PositionsX,
        PropertyId.BackgroundPositionY => v.Background.PositionsY,
        _ => v.Mask.PositionsX,
    };

    private static BackgroundSizeSpec[] SizesOf(in ComputedValues v, PropertyId id) => id == PropertyId.BackgroundSize ? v.Background.Sizes : v.Mask.Sizes;

    private static int CommonLength(int a, int b)
    {
        int x = a, y = b;
        while (y != 0)
        {
            (x, y) = (y, x % y);
        }

        return a / x * b;
    }

    private static bool AxesInterpolable(PositionAxis[] a, PositionAxis[] b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return false;
        }

        int n = CommonLength(a.Length, b.Length);
        if (n > MaxListLength)
        {
            return false;
        }

        for (int i = 0; i < n; i++)
        {
            PositionAxis x = a[i % a.Length], y = b[i % b.Length];
            if (!LengthLike(x.Offset, false) || !LengthLike(y.Offset, false))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SizesInterpolable(BackgroundSizeSpec[] a, BackgroundSizeSpec[] b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return false;
        }

        int n = CommonLength(a.Length, b.Length);
        if (n > MaxListLength)
        {
            return false;
        }

        for (int i = 0; i < n; i++)
        {
            BackgroundSizeSpec x = a[i % a.Length], y = b[i % b.Length];

            // A cover or contain item stays as it is beside the same keyword, and the other items of the list still interpolate.
            if (x.Kind != y.Kind
                || (x.Kind == BackgroundSizeKind.Explicit && (!SizeSideInterpolable(x.Width, y.Width) || !SizeSideInterpolable(x.Height, y.Height))))
            {
                return false;
            }
        }

        return true;
    }

    // `auto` against `auto` stays auto; any other pair needs two lengths (CSS Backgrounds 3: background-size is a repeatable list of
    // length-percentage or auto pairs, interpolated per item).
    private static bool SizeSideInterpolable(Length a, Length b) => (a.Kind == LengthKind.Auto && b.Kind == LengthKind.Auto) || (LengthLike(a, false) && LengthLike(b, false));

    private static Length LerpSizeSide(Length a, Length b, double t) => a.Kind == LengthKind.Auto ? a : LerpLength(a, b, t, true);

    private static PositionAxis[] LerpAxes(PositionAxis[] a, PositionAxis[] b, double t)
    {
        int n = CommonLength(a.Length, b.Length);
        var r = new PositionAxis[n];
        for (int i = 0; i < n; i++)
        {
            PositionAxis x = a[i % a.Length], y = b[i % b.Length];
            if (x.FromEnd != y.FromEnd)
            {
                (x, y) = (AxisFromStart(x), AxisFromStart(y));
            }

            r[i] = new PositionAxis(LerpOffset(x.Offset, y.Offset, t), x.FromEnd);
        }

        return r;
    }

    // An offset from the right or bottom edge written from the left or top one, so that offsets from opposite edges can be combined
    // (CSS Backgrounds 3 section 3.6: right 20px is calc(100% - 20px)).
    private static PositionAxis AxisFromStart(PositionAxis axis)
    {
        if (!axis.FromEnd)
        {
            return axis;
        }

        Length offset = axis.Offset;
        if (offset.Kind == LengthKind.Percent)
        {
            return new PositionAxis(new Length(LengthKind.Percent, 100 - offset.Value), false);
        }

        return ParseOffset("calc(100% - " + UnzoomedCss(offset) + ")") is { } from ? new PositionAxis(from, false) : axis;
    }

    private static Length? ParseOffset(string text) =>
        CssQuantity.TryParse(CssTree.ParseComponentValueList(text).Values, QuantityKinds.LengthPercentage, out CssQuantity q)
            ? new Length(LengthKind.Calc, 0, new CalcValue(q, LengthContext.Default, AnimZoom))
            : null;

    // A position keeps its percentage term when it is zero, calc(0% + 5px): the two refer to different boxes.
    private static Length LerpOffset(Length a, Length b, double t)
    {
        bool mixed = (a.Kind == LengthKind.Percent && a.Value == 0 && b.Kind == LengthKind.Px)
            || (b.Kind == LengthKind.Percent && b.Value == 0 && a.Kind == LengthKind.Px);
        if (!mixed || t == 1)
        {
            return LerpLength(a, b, t, false);
        }

        if (t == 0)
        {
            return a;
        }

        // The zero percentage is written as 0% whatever its weight is (a weight below zero would write -0%).
        (Length px, double weight) = a.Kind == LengthKind.Px ? (a, 1 - t) : (b, t);
        return ParseOffset("calc(0% + " + UnzoomedCss(px) + " * " + CssText.Number(weight) + ")") ?? LerpLength(a, b, t, false);
    }

    private static BackgroundSizeSpec[] LerpSizes(BackgroundSizeSpec[] a, BackgroundSizeSpec[] b, double t)
    {
        int n = CommonLength(a.Length, b.Length);
        var r = new BackgroundSizeSpec[n];
        for (int i = 0; i < n; i++)
        {
            BackgroundSizeSpec x = a[i % a.Length], y = b[i % b.Length];
            r[i] = x.Kind != BackgroundSizeKind.Explicit ? x : new BackgroundSizeSpec(BackgroundSizeKind.Explicit, LerpSizeSide(x.Width, y.Width, t), LerpSizeSide(x.Height, y.Height, t));
        }

        return r;
    }

    // Repeatable lists add item by item, each list repeated to the length of the other (CSS Values 4 section 3.1).
    private static void AddLayered(PropertyId id, in ComputedValues under, in ComputedValues effect, ref ComputedValues result)
    {
        static PositionAxis[] Axes(PositionAxis[] a, PositionAxis[] b)
        {
            var r = new PositionAxis[CommonLength(a.Length, b.Length)];
            for (int i = 0; i < r.Length; i++)
            {
                PositionAxis x = a[i % a.Length], y = b[i % b.Length];
                if (x.FromEnd != y.FromEnd)
                {
                    (x, y) = (AxisFromStart(x), AxisFromStart(y));
                }

                r[i] = new PositionAxis(AddLengths(x.Offset, y.Offset, false), x.FromEnd);
            }

            return r;
        }

        static BackgroundSizeSpec[] Sizes(BackgroundSizeSpec[] a, BackgroundSizeSpec[] b)
        {
            var r = new BackgroundSizeSpec[CommonLength(a.Length, b.Length)];
            for (int i = 0; i < r.Length; i++)
            {
                BackgroundSizeSpec x = a[i % a.Length], y = b[i % b.Length];
                r[i] = x.Kind != BackgroundSizeKind.Explicit ? x : new BackgroundSizeSpec(BackgroundSizeKind.Explicit,
                    x.Width.Kind == LengthKind.Auto ? x.Width : AddLengths(x.Width, y.Width, true),
                    x.Height.Kind == LengthKind.Auto ? x.Height : AddLengths(x.Height, y.Height, true));
            }

            return r;
        }

        switch (id)
        {
            case PropertyId.BackgroundPositionX:
                result.Background = result.Background.With(positionsX: Axes(under.Background.PositionsX, effect.Background.PositionsX));
                break;
            case PropertyId.BackgroundPositionY:
                result.Background = result.Background.With(positionsY: Axes(under.Background.PositionsY, effect.Background.PositionsY));
                break;
            case PropertyId.BackgroundSize:
                result.Background = result.Background.With(sizes: Sizes(under.Background.Sizes, effect.Background.Sizes));
                break;
            case PropertyId.MaskPosition:
            {
                MaskSpec m = result.Mask.Copy();
                m.PositionsX = Axes(under.Mask.PositionsX, effect.Mask.PositionsX);
                m.PositionsY = Axes(under.Mask.PositionsY, effect.Mask.PositionsY);
                result.Mask = m;
                break;
            }

            default:
            {
                MaskSpec m = result.Mask.Copy();
                m.Sizes = Sizes(under.Mask.Sizes, effect.Mask.Sizes);
                result.Mask = m;
                break;
            }
        }
    }

    private static bool LayeredInterpolable(PropertyId id, in ComputedValues a, in ComputedValues b) => id switch
    {
        PropertyId.BackgroundSize or PropertyId.MaskSize => SizesInterpolable(SizesOf(in a, id), SizesOf(in b, id)),
        PropertyId.MaskPosition => AxesInterpolable(a.Mask.PositionsX, b.Mask.PositionsX) && AxesInterpolable(a.Mask.PositionsY, b.Mask.PositionsY),
        _ => AxesInterpolable(AxesOf(in a, id), AxesOf(in b, id)),
    };

    private static void InterpolateLayered(PropertyId id, in ComputedValues from, in ComputedValues to, double t, ref ComputedValues result)
    {
        switch (id)
        {
            case PropertyId.BackgroundPositionX:
                result.Background = result.Background.With(positionsX: LerpAxes(from.Background.PositionsX, to.Background.PositionsX, t));
                break;
            case PropertyId.BackgroundPositionY:
                result.Background = result.Background.With(positionsY: LerpAxes(from.Background.PositionsY, to.Background.PositionsY, t));
                break;
            case PropertyId.BackgroundSize:
                result.Background = result.Background.With(sizes: LerpSizes(from.Background.Sizes, to.Background.Sizes, t));
                break;
            case PropertyId.MaskPosition:
            {
                MaskSpec m = result.Mask.Copy();
                m.PositionsX = LerpAxes(from.Mask.PositionsX, to.Mask.PositionsX, t);
                m.PositionsY = LerpAxes(from.Mask.PositionsY, to.Mask.PositionsY, t);
                result.Mask = m;
                break;
            }

            default:
            {
                MaskSpec m = result.Mask.Copy();
                m.Sizes = LerpSizes(from.Mask.Sizes, to.Mask.Sizes, t);
                result.Mask = m;
                break;
            }
        }
    }

    // CSS Sizing 4 §5.1 aspect-ratio animation type: "by computed value type", the ratios interpolated geometrically (CSS Values 4 §"Interpolation
    // of ratios": the logarithm of the ratio is interpolated). Neither value may be degenerate, and both or neither carry `auto`.
    private static bool AspectRatioInterpolable(in ComputedValues a, in ComputedValues b) =>
        a.AspectRatioAuto == b.AspectRatioAuto && a.AspectRatioWidth > 0 && a.AspectRatioHeight > 0 && b.AspectRatioWidth > 0 && b.AspectRatioHeight > 0;

    private static void InterpolateAspectRatio(in ComputedValues from, in ComputedValues to, double t, ref ComputedValues result)
    {
        result.AspectRatioAuto = from.AspectRatioAuto;
        // An interpolated ratio is one number over 1, at the ends too. An easing curve may carry progress past either end, where the ratio
        // is extrapolated.
        double ra = from.AspectRatioWidth / from.AspectRatioHeight, rb = to.AspectRatioWidth / to.AspectRatioHeight;
        result.AspectRatioWidth = t == 0 ? ra : t == 1 ? rb : Math.Exp(Lerp(Math.Log(ra), Math.Log(rb), t));
        result.AspectRatioHeight = 1;
    }

    private static GridTrackList GridOf(in ComputedValues v, PropertyId id) => id == PropertyId.GridTemplateColumns ? v.GridTemplateColumns : v.GridTemplateRows;

    // CSS Grid 2 section 7.2: lists of the same length interpolate track by track, and a track whose two sizes do not combine changes
    // discretely on its own, as the line names do; lists of different lengths are discrete as a whole.
    private static bool GridInterpolable(GridTrackList a, GridTrackList b) =>
        !a.IsSubgrid && !b.IsSubgrid && !a.IsEmpty && !b.IsEmpty && a.AutoFit == b.AutoFit && a.HasAutoRepeat == b.HasAutoRepeat
        && a.Head.Length == b.Head.Length && a.Auto.Length == b.Auto.Length && a.Tail.Length == b.Tail.Length
        // A list written with repeat() is kept in that form: both repeat alike, or no track changes on its own.
        && (a.Written is null && b.Written is null || (a.Written is not null && b.Written is not null ? SameRepeats(a.Written, b.Written) : AllTracksMatch(a, b)));

    private static bool AllTracksMatch(GridTrackList a, GridTrackList b) => TracksMatch(a.Head, b.Head) && TracksMatch(a.Auto, b.Auto) && TracksMatch(a.Tail, b.Tail);

    private static bool TracksMatch(GridTrackSize[] a, GridTrackSize[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (!BreadthMatches(a[i].Min, b[i].Min) || !BreadthMatches(a[i].Max, b[i].Max))
            {
                return false;
            }
        }

        return true;
    }

    private static bool BreadthMatches(GridBreadth a, GridBreadth b)
    {
        if (a.Kind != b.Kind)
        {
            return false;
        }

        return a.Kind switch
        {
            GridBreadthKind.Length or GridBreadthKind.FitContent => LengthLike(a.Length, false) && LengthLike(b.Length, false),
            _ => true,
        };
    }

    private static GridBreadth LerpBreadth(GridBreadth a, GridBreadth b, double t) => a.Kind switch
    {
        GridBreadthKind.Length => new GridBreadth(GridBreadthKind.Length, LerpLength(a.Length, b.Length, t, true), 0),
        GridBreadthKind.FitContent => new GridBreadth(GridBreadthKind.FitContent, LerpLength(a.Length, b.Length, t, true), 0),
        GridBreadthKind.Flex => new GridBreadth(GridBreadthKind.Flex, default, Math.Max(0, Lerp(a.Flex, b.Flex, t))),
        _ => a,
    };

    private static GridTrackSize[] LerpTracks(GridTrackSize[] a, GridTrackSize[] b, double t)
    {
        var r = new GridTrackSize[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            bool low = BreadthMatches(a[i].Min, b[i].Min), high = BreadthMatches(a[i].Max, b[i].Max);
            // The two arguments of minmax() interpolate each on its own: one that cannot changes halfway while the other moves. A size
            // written as one value is one thing, and changes as a whole.
            if ((low && high) || ((low || high) && IsMinMax(a[i]) && IsMinMax(b[i])))
            {
                r[i] = new GridTrackSize(
                    low ? LerpBreadth(a[i].Min, b[i].Min, t) : t < 0.5 ? a[i].Min : b[i].Min,
                    high ? LerpBreadth(a[i].Max, b[i].Max, t) : t < 0.5 ? a[i].Max : b[i].Max);
            }
            else
            {
                r[i] = t < 0.5 ? a[i] : b[i];
            }
        }

        return r;
    }

    private static bool IsMinMax(GridTrackSize size) => size.ToCss().StartsWith("minmax(", StringComparison.Ordinal);

    private static GridTrackList LerpGrid(GridTrackList a, GridTrackList b, double t)
    {
        GridTrackList names = t < 0.5 ? a : b;
        GridTrackSize[] head = LerpTracks(a.Head, b.Head, t);
        return new(false, head, names.HeadNames, LerpTracks(a.Auto, b.Auto, t), names.AutoNames, a.AutoFit, LerpTracks(a.Tail, b.Tail, t), names.TailNames, a.HasAutoRepeat, Rewrite(names.Written, head));
    }

    // The repeat() form of a list with its tracks replaced by those of an interpolated or added list, which repeats alike; null when there is
    // no such form or the tracks do not fill it.
    private static string? Rewrite(string? written, GridTrackSize[] tracks)
    {
        if (written is null)
        {
            return null;
        }

        var text = new System.Text.StringBuilder();
        int next = 0;
        for (int i = 0; i < written.Length;)
        {
            int depth = 0, end = i;
            while (end < written.Length && (depth > 0 || written[end] != ' '))
            {
                depth += written[end] is '(' or '[' ? 1 : written[end] is ')' or ']' ? -1 : 0;
                end++;
            }

            if (written[i] == '[')
            {
                text.Append(written, i, end - i);
            }
            else if (written.AsSpan(i).StartsWith("repeat(", StringComparison.Ordinal))
            {
                int comma = written.IndexOf(',', i);
                if (!int.TryParse(written.AsSpan(i + 7, comma - i - 7), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int count)
                    || Rewrite(written[(comma + 2)..(end - 1)], tracks[next..]) is not { } inner)
                {
                    return null;
                }

                text.Append(written, i, comma + 2 - i).Append(inner).Append(')');
                next += (int)Math.Min(tracks.Length, (long)count * TrackCount(written.AsSpan(comma + 2, end - comma - 3)));
            }
            else if (next < tracks.Length)
            {
                text.Append(tracks[next++].ToCss());
            }
            else
            {
                return null;
            }

            i = end + 1;
            if (i < written.Length)
            {
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    // The number of track sizes in the space-separated inside of a repeat().
    private static int TrackCount(ReadOnlySpan<char> list)
    {
        int count = 0, depth = 0;
        for (int i = 0; i < list.Length; i++)
        {
            if (depth == 0 && (i == 0 || list[i - 1] == ' ') && list[i] != '[')
            {
                count++;
            }

            depth += list[i] is '(' or '[' ? 1 : list[i] is ')' or ']' ? -1 : 0;
        }

        return count;
    }

    // CSS Grid 2 section 7.2.5: track lists add track by track; a pair of sizes that does not combine takes the added one, as do line names.
    private static GridTrackList AddGrid(GridTrackList a, GridTrackList b)
    {
        GridTrackSize[] head = AddTracks(a.Head, b.Head);
        return new(false, head, b.HeadNames, AddTracks(a.Auto, b.Auto), b.AutoNames, b.AutoFit, AddTracks(a.Tail, b.Tail), b.TailNames, b.HasAutoRepeat, Rewrite(b.Written, head));
    }

    private static GridTrackSize[] AddTracks(GridTrackSize[] a, GridTrackSize[] b)
    {
        var r = new GridTrackSize[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            bool low = BreadthMatches(a[i].Min, b[i].Min), high = BreadthMatches(a[i].Max, b[i].Max);
            r[i] = (low && high) || ((low || high) && IsMinMax(a[i]) && IsMinMax(b[i]))
                ? new GridTrackSize(low ? AddBreadth(a[i].Min, b[i].Min) : b[i].Min, high ? AddBreadth(a[i].Max, b[i].Max) : b[i].Max)
                : b[i];
        }

        return r;
    }

    private static GridBreadth AddBreadth(GridBreadth a, GridBreadth b) => a.Kind switch
    {
        GridBreadthKind.Length => new GridBreadth(GridBreadthKind.Length, AddLengths(a.Length, b.Length, true), 0),
        GridBreadthKind.FitContent => new GridBreadth(GridBreadthKind.FitContent, AddLengths(a.Length, b.Length, true), 0),
        GridBreadthKind.Flex => new GridBreadth(GridBreadthKind.Flex, default, a.Flex + b.Flex),
        _ => b,
    };

    // Lists written with integer repeat() combine only when they repeat alike: the same counts in the same order.
    private static bool SameRepeats(string a, string b)
    {
        int i = 0, k = 0;
        while (true)
        {
            i = a.IndexOf("repeat(", i, StringComparison.Ordinal);
            k = b.IndexOf("repeat(", k, StringComparison.Ordinal);
            if (i < 0 || k < 0)
            {
                return i < 0 && k < 0;
            }

            int endA = a.IndexOf(',', i), endB = b.IndexOf(',', k);
            if (endA < 0 || endB < 0 || !a.AsSpan(i, endA - i).SequenceEqual(b.AsSpan(k, endB - k)) || TrackCountAt(a, endA) != TrackCountAt(b, endB))
            {
                return false;
            }

            i = endA;
            k = endB;
        }
    }

    private static int TrackCountAt(string written, int comma)
    {
        int depth = 0, end = comma;
        while (end < written.Length && (depth >= 0))
        {
            depth += written[end] == '(' ? 1 : written[end] == ')' ? -1 : 0;
            end++;
        }

        return TrackCount(written.AsSpan(comma + 2, end - comma - 3));
    }
}
