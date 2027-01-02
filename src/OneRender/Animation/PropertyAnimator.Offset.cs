using System.Text;
using OneRender.Painting;
using OneRender.Style;
using CssTree = RecursiveAI.OneHtml.Css.CssTree;
using LengthContext = RecursiveAI.OneHtml.Css.LengthContext;
using CssQuantity = RecursiveAI.OneHtml.Css.CssQuantity;
using QuantityKinds = RecursiveAI.OneHtml.Css.QuantityKinds;

namespace OneRender.Animation;

// Interpolation of the CSS Motion Path 1 properties (each property's "Animation type: by computed value").
internal static partial class PropertyAnimator
{
    private static bool OffsetInterpolable(PropertyId id, in ComputedValues a, in ComputedValues b)
    {
        switch (id)
        {
            case PropertyId.OffsetRotate:
                // §2.5: the angles interpolate when both have auto or neither does.
                return a.OffsetRotate.Auto == b.OffsetRotate.Auto;
            case PropertyId.OffsetPosition:
                return a.OffsetPosition.Kind == OffsetPositionKind.Position && b.OffsetPosition.Kind == OffsetPositionKind.Position
                    && PositionsInterpolable(a.OffsetPosition.Position, b.OffsetPosition.Position);
            case PropertyId.OffsetAnchor:
                return !a.OffsetAnchor.IsAuto && !b.OffsetAnchor.IsAuto && PositionsInterpolable(a.OffsetAnchor.Position, b.OffsetAnchor.Position);
            default:
                return PathsInterpolable(a.OffsetPath, b.OffsetPath);
        }
    }

    private static bool PositionsInterpolable(PositionSpec pa, PositionSpec pb) =>
        LengthLike(pa.X.Offset, false) && LengthLike(pb.X.Offset, false)
        && LengthLike(pa.Y.Offset, false) && LengthLike(pb.Y.Offset, false);

    private static void InterpolateOffset(PropertyId id, in ComputedValues from, in ComputedValues to, double t, ref ComputedValues result)
    {
        switch (id)
        {
            case PropertyId.OffsetRotate:
                result.OffsetRotate = new OffsetRotateSpec(from.OffsetRotate.Auto, Lerp(from.OffsetRotate.Degrees, to.OffsetRotate.Degrees, t));
                break;
            case PropertyId.OffsetPosition:
                result.OffsetPosition = new OffsetPositionSpec(OffsetPositionKind.Position, LerpPosition(from.OffsetPosition.Position, to.OffsetPosition.Position, t));
                break;
            case PropertyId.OffsetAnchor:
                result.OffsetAnchor = new OffsetAnchorSpec(false, LerpPosition(from.OffsetAnchor.Position, to.OffsetAnchor.Position, t));
                break;
            default:
                result.OffsetPath = LerpPaths(from.OffsetPath, to.OffsetPath, t);
                break;
        }
    }

    // CSS Motion Path 1: angles add when both or neither have auto, positions add axis by axis, and rays of one size add their angles.
    private static bool AddOffset(PropertyId id, in ComputedValues under, in ComputedValues effect, ref ComputedValues result)
    {
        switch (id)
        {
            case PropertyId.OffsetRotate when under.OffsetRotate.Auto == effect.OffsetRotate.Auto:
                result.OffsetRotate = new OffsetRotateSpec(effect.OffsetRotate.Auto, under.OffsetRotate.Degrees + effect.OffsetRotate.Degrees);
                return true;
            case PropertyId.OffsetPosition when OffsetInterpolable(id, in under, in effect):
                result.OffsetPosition = new OffsetPositionSpec(OffsetPositionKind.Position, AddPosition(under.OffsetPosition.Position, effect.OffsetPosition.Position));
                return true;
            case PropertyId.OffsetAnchor when OffsetInterpolable(id, in under, in effect):
                result.OffsetAnchor = new OffsetAnchorSpec(false, AddPosition(under.OffsetAnchor.Position, effect.OffsetAnchor.Position));
                return true;
            case PropertyId.OffsetPath when under.OffsetPath.Kind == OffsetPathKind.Ray && PathsInterpolable(under.OffsetPath, effect.OffsetPath):
                {
                    OffsetPathSpec a = under.OffsetPath, b = effect.OffsetPath;
                    var sum = new OffsetPathSpec(OffsetPathKind.Ray, b.Text)
                    {
                        Box = b.Box,
                        RayDegrees = a.RayDegrees + b.RayDegrees,
                        RaySize = b.RaySize,
                        RayContain = b.RayContain,
                        At = b.At,
                    };
                    result.OffsetPath = LerpPaths(sum, sum, 0);
                    return true;
                }

            default:
                return false;
        }
    }

    private static PositionSpec AddPosition(PositionSpec a, PositionSpec b)
    {
        (PositionAxis ax, PositionAxis bx) = SameEdge(a.X, b.X);
        (PositionAxis ay, PositionAxis by) = SameEdge(a.Y, b.Y);
        return new(new PositionAxis(AddLengths(ax.Offset, bx.Offset, false), ax.FromEnd), new PositionAxis(AddLengths(ay.Offset, by.Offset, false), ay.FromEnd));
    }

    private static PositionSpec LerpPosition(PositionSpec a, PositionSpec b, double t)
    {
        (PositionAxis ax, PositionAxis bx) = SameEdge(a.X, b.X);
        (PositionAxis ay, PositionAxis by) = SameEdge(a.Y, b.Y);
        return new(
            new PositionAxis(LerpLength(ax.Offset, bx.Offset, t, false), ax.FromEnd),
            new PositionAxis(LerpLength(ay.Offset, by.Offset, t, false), ay.FromEnd));
    }

    // CSS Values 4 section 9.3: a position measured from the end edge is calc(100% - offset) from the start one, which two sides measured
    // from different edges are combined as.
    private static (PositionAxis, PositionAxis) SameEdge(PositionAxis a, PositionAxis b) =>
        a.FromEnd == b.FromEnd ? (a, b) : (FromStart(a), FromStart(b));

    private static PositionAxis FromStart(PositionAxis axis)
    {
        if (!axis.FromEnd)
        {
            return axis;
        }

        Length offset = axis.Offset;
        if (offset.Kind == LengthKind.Percent)
        {
            return new PositionAxis(Length.FromPercent(100 - offset.Value), false);
        }

        string text = "calc(100% - " + UnzoomedCss(offset) + ")";
        return CssQuantity.TryParse(CssTree.ParseComponentValueList(text).Values, QuantityKinds.LengthPercentage, out CssQuantity q)
            ? new PositionAxis(new Length(LengthKind.Calc, 0, new CalcValue(q, LengthContext.Default, AnimZoom)), false)
            : axis;
    }

    // §2.1 and CSS Shapes 1 "Interpolation of basic shapes": the same function and coord-box with matching arguments.
    private static bool PathsInterpolable(OffsetPathSpec a, OffsetPathSpec b)
    {
        AsOneFunction(ref a, ref b);
        if (a.Kind != b.Kind || a.Box != b.Box)
        {
            return false;
        }

        switch (a.Kind)
        {
            case OffsetPathKind.Ray:
                return a.RaySize == b.RaySize && a.RayContain == b.RayContain && (a.At is null) == (b.At is null)
                    && (a.At is null || PositionsInterpolable(a.At.Value, b.At!.Value));
            case OffsetPathKind.Inset:
            case OffsetPathKind.Circle:
            case OffsetPathKind.Ellipse:
            case OffsetPathKind.Polygon:
                return a.Clip is not null && b.Clip is not null && (a.At is null) == (b.At is null) && ClipPathsInterpolable(a.Clip, b.Clip);
            case OffsetPathKind.Path:
                return a.Clip?.PathData is { } pathA && b.Clip?.PathData is { } pathB
                    ? PathsHaveSameStructure(pathA, pathB)
                    : SameStructure(a.PathGeometry, b.PathGeometry);
            case OffsetPathKind.Rect:
            case OffsetPathKind.Xywh:
                return a.Radii.Length == b.Radii.Length && AllLengthsNoAuto(EdgeLengths(a)) && AllLengthsNoAuto(EdgeLengths(b)) && AllLengths(a.Radii) && AllLengths(b.Radii);
            case OffsetPathKind.Shape:
                return ShapesInterpolable(a, b);
            default:
                return false;
        }
    }

    // CSS Shapes 2 "Interpolating the shape() Function": a path() beside a shape() takes the form of a shape() with the same commands.
    private static void AsOneFunction(ref OffsetPathSpec a, ref OffsetPathSpec b)
    {
        if (a.Kind == OffsetPathKind.Path && b.Kind == OffsetPathKind.Shape)
        {
            a = AsShape(a);
        }
        else if (b.Kind == OffsetPathKind.Path && a.Kind == OffsetPathKind.Shape)
        {
            b = AsShape(b);
        }
        else if (a.Kind != b.Kind && IsRectangle(a.Kind) && IsRectangle(b.Kind))
        {
            // CSS Shapes 1 section 4: rect() and xywh() interpolate as the inset() they are equivalent to.
            (a, b) = (AsInsetPath(a), AsInsetPath(b));
        }
    }

    private static bool IsRectangle(OffsetPathKind kind) => kind is OffsetPathKind.Inset or OffsetPathKind.Rect or OffsetPathKind.Xywh;

    private static OffsetPathSpec AsInsetPath(OffsetPathSpec path)
    {
        if (path.Kind == OffsetPathKind.Inset)
        {
            return path;
        }

        var clip = new ClipPathSpec(ClipPathKind.Shape, path.Text) { Shape = path.Kind == OffsetPathKind.Rect ? ShapeKind.Rect : ShapeKind.Xywh, Lengths = path.Lengths, Radii = path.Radii };
        return new OffsetPathSpec(OffsetPathKind.Inset, path.Text) { Box = path.Box, Clip = clip };
    }

    private static OffsetPathSpec AsShape(OffsetPathSpec path)
    {
        if (path.Clip is not { PathData: { } data } clip || PathInterpolation.ToShape(data, clip.PathZoom, OffsetPathSpec.MaxShapeCommands, out PositionSpec from) is not { } commands)
        {
            return path;
        }

        return new OffsetPathSpec(OffsetPathKind.Shape, path.Text)
        {
            Box = path.Box,
            StartX = from.X.Offset,
            StartY = from.Y.Offset,
            Commands = commands,
            EvenOdd = clip.EvenOdd,
        };
    }

    // CSS Shapes 1 section 3.1: an auto edge of rect() is that edge of the reference box (top and left 0%, right and bottom 100%).
    private static Length[] EdgeLengths(OffsetPathSpec spec)
    {
        Length[] items = spec.Lengths;
        if (spec.Kind != OffsetPathKind.Rect || items.Length != 4 || !(items[0].IsAuto || items[1].IsAuto || items[2].IsAuto || items[3].IsAuto))
        {
            return items;
        }

        var edges = (Length[])items.Clone();
        for (int i = 0; i < 4; i++)
        {
            if (edges[i].IsAuto)
            {
                edges[i] = Length.FromPercent(i is 1 or 2 ? 100 : 0);
            }
        }

        return edges;
    }

    private static bool AllLengthsNoAuto(Length[] items)
    {
        foreach (Length l in items)
        {
            if (l.IsAuto)
            {
                return false;
            }
        }

        return AllLengths(items);
    }

    private static bool SameStructure(PathBuffer? a, PathBuffer? b)
    {
        if (a is null || b is null || a.VerbCount != b.VerbCount || a.CoordCount != b.CoordCount)
        {
            return false;
        }

        return a.Verbs.SequenceEqual(b.Verbs);
    }

    private static bool ShapesInterpolable(OffsetPathSpec a, OffsetPathSpec b) =>
        a.EvenOdd == b.EvenOdd && a.StartEnds == b.StartEnds && CommandsMatch(a.Commands, b.Commands);

    // The path whose every coordinate is the mix of the two paths' (which have the same verbs), as geometry and as path data.
    private static void MixPaths(PathBuffer pa, PathBuffer pb, double t, PathBuffer geometry, StringBuilder data)
    {
        ReadOnlySpan<byte> verbs = pa.Verbs;
        ReadOnlySpan<float> ca = pa.Coords, cb = pb.Coords;
        int c = 0;
        foreach (byte vb in verbs)
        {
            switch ((PathVerb)vb)
            {
                case PathVerb.Move:
                    {
                        float x = Mix(ca[c], cb[c], t), y = Mix(ca[c + 1], cb[c + 1], t);
                        geometry.MoveTo(x, y);
                        data.Append('M').Append(CssText.Number(x)).Append(' ').Append(CssText.Number(y));
                        c += 2;
                        break;
                    }

                case PathVerb.Line:
                    {
                        float x = Mix(ca[c], cb[c], t), y = Mix(ca[c + 1], cb[c + 1], t);
                        geometry.LineTo(x, y);
                        data.Append('L').Append(CssText.Number(x)).Append(' ').Append(CssText.Number(y));
                        c += 2;
                        break;
                    }

                case PathVerb.Quad:
                    {
                        float x1 = Mix(ca[c], cb[c], t), y1 = Mix(ca[c + 1], cb[c + 1], t), x = Mix(ca[c + 2], cb[c + 2], t), y = Mix(ca[c + 3], cb[c + 3], t);
                        geometry.QuadTo(x1, y1, x, y);
                        data.Append('Q').Append(CssText.Number(x1)).Append(' ').Append(CssText.Number(y1)).Append(' ').Append(CssText.Number(x)).Append(' ').Append(CssText.Number(y));
                        c += 4;
                        break;
                    }

                case PathVerb.Cubic:
                    {
                        float x1 = Mix(ca[c], cb[c], t), y1 = Mix(ca[c + 1], cb[c + 1], t), x2 = Mix(ca[c + 2], cb[c + 2], t), y2 = Mix(ca[c + 3], cb[c + 3], t);
                        float x = Mix(ca[c + 4], cb[c + 4], t), y = Mix(ca[c + 5], cb[c + 5], t);
                        geometry.CubicTo(x1, y1, x2, y2, x, y);
                        data.Append('C').Append(CssText.Number(x1)).Append(' ').Append(CssText.Number(y1)).Append(' ').Append(CssText.Number(x2)).Append(' ')
                            .Append(CssText.Number(y2)).Append(' ').Append(CssText.Number(x)).Append(' ').Append(CssText.Number(y));
                        c += 6;
                        break;
                    }

                default:
                    geometry.Close();
                    data.Append('Z');
                    break;
            }
        }

    }

    private static OffsetPathSpec LerpPaths(OffsetPathSpec a, OffsetPathSpec b, double t)
    {
        AsOneFunction(ref a, ref b);
        string boxText = a.Box == GeometryBox.BorderBox ? string.Empty : " " + OffsetPathSpec.CoordBoxName(a.Box);
        switch (a.Kind)
        {
            case OffsetPathKind.Ray:
                {
                    double deg = Lerp(a.RayDegrees, b.RayDegrees, t);
                    PositionSpec? at = a.At is { } pa ? LerpPosition(pa, b.At!.Value, t) : null;
                    var sb = new StringBuilder("ray(").Append(CssText.Number(deg)).Append("deg").Append(a.RaySize switch
                    {
                        RaySizeKind.ClosestSide => string.Empty, // the default size is left out
                        RaySizeKind.ClosestCorner => " closest-corner",
                        RaySizeKind.FarthestSide => " farthest-side",
                        RaySizeKind.FarthestCorner => " farthest-corner",
                        _ => " sides",
                    });
                    if (a.RayContain)
                    {
                        sb.Append(" contain");
                    }

                    if (at is { } p)
                    {
                        sb.Append(" at ").Append(StyleComputer.OffsetPositionText(p));
                    }

                    sb.Append(')').Append(boxText);
                    return new OffsetPathSpec(OffsetPathKind.Ray, sb.ToString()) { Box = a.Box, RayDegrees = deg, RaySize = a.RaySize, RayContain = a.RayContain, At = at };
                }

            case OffsetPathKind.Inset:
            case OffsetPathKind.Circle:
            case OffsetPathKind.Ellipse:
            case OffsetPathKind.Polygon:
                {
                    ClipPathSpec clip = LerpClipPaths(a.Clip!, b.Clip!, t);
                    PositionSpec? at = a.At is not null ? clip.Center : null;
                    return new OffsetPathSpec(a.Kind, clip.Text + boxText) { Box = a.Box, Clip = clip, At = at };
                }

            case OffsetPathKind.Path:
                {
                    var geometry = new PathBuffer();
                    string d;
                    if (a.Clip?.PathData is { } from && b.Clip?.PathData is { } to)
                    {
                        d = PathInterpolation.Mix(from, to, t);
                        PathDataParser.Parse(d, geometry, 0, 0, out _);
                    }
                    else
                    {
                        var data = new StringBuilder();
                        MixPaths(a.PathGeometry!, b.PathGeometry!, t, geometry, data);
                        d = data.ToString();
                    }

                    var clip = new ClipPathSpec(ClipPathKind.Shape, "path(\"" + d + "\")") { Shape = ShapeKind.Path, PathData = d };
                    return new OffsetPathSpec(OffsetPathKind.Path, "path(\"" + d + "\")" + boxText) { Box = a.Box, Clip = clip, Geometry = geometry };
                }

            case OffsetPathKind.Rect:
            case OffsetPathKind.Xywh:
                {
                    Length[] l = LerpAll(EdgeLengths(a), EdgeLengths(b), t, false);
                    Length[] r = LerpAll(a.Radii, b.Radii, t, true);
                    var sb = new StringBuilder(a.Kind == OffsetPathKind.Rect ? "rect(" : "xywh(");
                    for (int i = 0; i < 4; i++)
                    {
                        sb.Append(i > 0 ? " " : string.Empty).Append(l[i].ToCss());
                    }

                    foreach (Length rl in r)
                    {
                        sb.Append(' ').Append(rl.ToCss());
                    }

                    sb.Append(')').Append(boxText);
                    return new OffsetPathSpec(a.Kind, sb.ToString()) { Box = a.Box, Lengths = l, Radii = r };
                }

            default:
                {
                    ShapeCommand[] cmds = LerpCommands(a.Commands, b.Commands, t);
                    Length sx = LerpLength(a.StartX, b.StartX, t, false), sy = LerpLength(a.StartY, b.StartY, t, false);
                    var from = new PositionSpec(new PositionAxis(sx, (a.StartEnds & ShapeEnds.X) != 0), new PositionAxis(sy, (a.StartEnds & ShapeEnds.Y) != 0));
                    return new OffsetPathSpec(OffsetPathKind.Shape, ShapeText.Function(a.EvenOdd, from, cmds) + boxText) { Box = a.Box, StartX = sx, StartY = sy, StartEnds = a.StartEnds, Commands = cmds, EvenOdd = a.EvenOdd };
                }
        }
    }

    private static float Mix(float a, float b, double t) => (float)(a + ((b - a) * t));
}
