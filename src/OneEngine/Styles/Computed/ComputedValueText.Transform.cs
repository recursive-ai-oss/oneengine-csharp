using OneRender.Painting;
using System.Numerics;
using System.Text;

namespace OneRender.Style;

// Serialization of the transform properties, as getComputedStyle gives them.
internal static partial class ComputedValueText
{
    // Transforms 1 §15 (serializing a <transform-list>): the resolved value is the matrix the list makes, as matrix() when it is a 2D
    // transform and matrix3d() otherwise; percentages resolve against the reference box (width and height of the border box).
    internal static string TransformText(TransformSpec spec, double refWidth, double refHeight)
    {
        if (spec.IsNone)
        {
            return "none";
        }

        Matrix4x4 m = spec.ToMatrix(refWidth, refHeight);
        bool flat = m.M13 == 0 && m.M14 == 0 && m.M23 == 0 && m.M24 == 0 && m.M31 == 0 && m.M32 == 0 && m.M34 == 0 && m.M43 == 0 && m.M33 == 1 && m.M44 == 1;
        var sb = new StringBuilder(flat ? "matrix(" : "matrix3d(");
        if (flat)
        {
            AppendNumbers(sb, [m.M11, m.M12, m.M21, m.M22, m.M41, m.M42]);
        }
        else
        {
            AppendNumbers(sb, [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44]);
        }

        return sb.Append(')').ToString();
    }

    internal static bool Is3D(TransformName name) => name is TransformName.TranslateZ or TransformName.Translate3d or TransformName.ScaleZ
        or TransformName.Scale3d or TransformName.RotateX or TransformName.RotateY or TransformName.RotateZ or TransformName.Rotate3d
        or TransformName.Matrix3d;

    // Transforms 2 section 12: the computed value is the list of functions, not their matrix; lengths and percentages stay as they are.
    // It is written as Typed OM reifies it, each function as its primitive with every argument.
    internal static string TransformListText(TransformSpec spec) => FunctionListText(spec, asWritten: false);

    // The same list as commitStyles() writes it: under the names the functions were written with, without the arguments that say nothing.
    internal static string TransformCommitText(TransformSpec spec) => FunctionListText(spec, asWritten: true);

    private static string FunctionListText(TransformSpec spec, bool asWritten)
    {
        if (spec.IsNone)
        {
            return "none";
        }

        var sb = new StringBuilder();
        foreach (TransformFunction f in spec.Functions)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            AppendFunction(sb, f, asWritten);
        }

        return sb.ToString();
    }

    private static void AppendFunction(StringBuilder sb, TransformFunction f, bool asWritten)
    {
        TransformName name = f.Name;
        switch (f.Kind)
        {
            case TransformKind.Translate:
                if (asWritten && name == TransformName.TranslateX)
                {
                    sb.Append("translateX(").Append(f.X.ToCss());
                }
                else if (asWritten && name == TransformName.TranslateY)
                {
                    sb.Append("translateY(").Append(f.Y.ToCss());
                }
                else if (asWritten && name == TransformName.TranslateZ)
                {
                    sb.Append("translateZ(").Append(SerializedText.Num(f.Z)).Append("px");
                }
                else if (Is3D(name) || f.Z != 0)
                {
                    sb.Append("translate3d(").Append(f.X.ToCss()).Append(", ").Append(f.Y.ToCss()).Append(", ").Append(SerializedText.Num(f.Z)).Append("px");
                }
                else
                {
                    sb.Append("translate(").Append(f.X.ToCss());
                    if (!asWritten || f.Y.Kind is not (LengthKind.Px or LengthKind.Percent) || f.Y.Value != 0)
                    {
                        sb.Append(", ").Append(f.Y.ToCss());
                    }
                }

                break;
            case TransformKind.Scale:
                if (asWritten && name is TransformName.ScaleX or TransformName.ScaleY or TransformName.ScaleZ)
                {
                    sb.Append(name == TransformName.ScaleX ? "scaleX(" : name == TransformName.ScaleY ? "scaleY(" : "scaleZ(")
                        .Append(SerializedText.Num(name == TransformName.ScaleX ? f.A : name == TransformName.ScaleY ? f.B : f.C));
                }
                else if (Is3D(name) || f.C != 1)
                {
                    sb.Append("scale3d(").Append(SerializedText.Num(f.A)).Append(", ").Append(SerializedText.Num(f.B)).Append(", ").Append(SerializedText.Num(f.C));
                }
                else
                {
                    sb.Append("scale(").Append(SerializedText.Num(f.A));
                    if (!asWritten || f.A != f.B)
                    {
                        sb.Append(", ").Append(SerializedText.Num(f.B));
                    }
                }

                break;
            case TransformKind.Rotate:
                if (asWritten && name is TransformName.RotateX or TransformName.RotateY or TransformName.RotateZ)
                {
                    sb.Append(name == TransformName.RotateX ? "rotateX(" : name == TransformName.RotateY ? "rotateY(" : "rotateZ(").Append(Degrees(f.Angle));
                }
                else if (!Is3D(name) && f.A == 0 && f.B == 0 && f.C == 1)
                {
                    sb.Append("rotate(").Append(Degrees(f.Angle));
                }
                else
                {
                    sb.Append("rotate3d(").Append(SerializedText.Num(f.A)).Append(", ").Append(SerializedText.Num(f.B)).Append(", ").Append(SerializedText.Num(f.C)).Append(", ").Append(Degrees(f.Angle));
                }

                break;
            case TransformKind.Skew:
                if (f.C == 1 || (f.C == 0 && name == TransformName.Unnamed && f.B == 0))
                {
                    sb.Append("skewX(").Append(Degrees(f.A));
                }
                else if (f.C == 2)
                {
                    sb.Append("skewY(").Append(Degrees(f.B));
                }
                else
                {
                    sb.Append("skew(").Append(Degrees(f.A)).Append(", ").Append(Degrees(f.B));
                }

                break;
            case TransformKind.Perspective:
                sb.Append("perspective(").Append(f.Z > 0 ? SerializedText.Num(f.Z) + "px" : "none");
                break;
            default:
                Matrix4x4 m = f.M;
                bool flat = name != TransformName.Matrix3d && m.M13 == 0 && m.M14 == 0 && m.M23 == 0 && m.M24 == 0 && m.M31 == 0 && m.M32 == 0
                    && m.M34 == 0 && m.M43 == 0 && m.M33 == 1 && m.M44 == 1;
                if (flat)
                {
                    sb.Append("matrix(");
                    AppendNumbers(sb, [m.M11, m.M12, m.M21, m.M22, m.M41, m.M42]);
                }
                else
                {
                    sb.Append("matrix3d(");
                    AppendNumbers(sb, [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44]);
                }

                break;
        }

        sb.Append(')');
    }

    private static string Degrees(double radians) => SerializedText.Num(radians * 180 / Math.PI) + "deg";

    private static void AppendNumbers(StringBuilder sb, ReadOnlySpan<float> values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            // Rounding noise of a trigonometric function (cos 90 degrees) is not a value anyone wrote.
            double x = Math.Abs(values[i]) < 1e-6 ? 0 : values[i];
            sb.Append(SerializedText.Num(x));
        }
    }

    // Transforms 2 §3: the individual properties keep the written lengths; y and z are left out while they are zero.
    private static string TranslateText(TransformSpec spec)
    {
        if (spec.IsNone)
        {
            return "none";
        }

        TransformFunction f = spec.Functions[0];
        string text = f.X.ToCss();
        if (f.Z != 0)
        {
            return text + " " + f.Y.ToCss() + " " + CssText.Px(f.Z);
        }

        return f.Y is { Kind: LengthKind.Px, Value: 0 } ? text : text + " " + f.Y.ToCss();
    }

    private static string RotateText(TransformSpec spec)
    {
        if (spec.IsNone)
        {
            return "none";
        }

        TransformFunction f = spec.Functions[0];
        double degrees = f.Angle * 180 / Math.PI;
        string angle = SerializedText.Num(degrees) + "deg";

        // CSS Transforms 2 section 5: an axis along x, y or z is written as its letter (z not at all), a negative one turning the angle round.
        if (f.B == 0 && f.C == 0 && f.A != 0)
        {
            return "x " + (f.A < 0 ? SerializedText.Num(-degrees) + "deg" : angle);
        }

        if (f.A == 0 && f.C == 0 && f.B != 0)
        {
            return "y " + (f.B < 0 ? SerializedText.Num(-degrees) + "deg" : angle);
        }

        if (f.A == 0 && f.B == 0 && f.C != 0)
        {
            return f.C < 0 ? SerializedText.Num(-degrees) + "deg" : angle;
        }

        return SerializedText.Num(f.A) + " " + SerializedText.Num(f.B) + " " + SerializedText.Num(f.C) + " " + angle;
    }

    private static string ScaleText(TransformSpec spec)
    {
        if (spec.IsNone)
        {
            return "none";
        }

        TransformFunction f = spec.Functions[0];
        string x = SerializedText.Num(f.A), y = SerializedText.Num(f.B);
        if (f.C != 1)
        {
            return x + " " + y + " " + SerializedText.Num(f.C);
        }

        return f.A == f.B ? x : x + " " + y;
    }

    // Filter Effects 1 §5 / CSS Color 4 §4.5: a drop-shadow() without a color uses currentcolor, which resolves to the element's color.
    private static string FilterText(FilterSpec spec, in ComputedValues v) =>
        CssText.UnscaleText(spec.Text.Contains("currentcolor", StringComparison.Ordinal) ? spec.Text.Replace("currentcolor", v.Color.ToCss(), StringComparison.Ordinal) : spec.Text);

    // CSS Shapes 1 §3 (serializing basic shapes): default parts are left out, rect() and xywh() become inset(), a path()'s data is
    // written with absolute commands and a space after each command and between numbers.
    private static string ClipPathText(ClipPathSpec spec)
    {
        if (spec.Kind != ClipPathKind.Shape)
        {
            return spec.Text;
        }

        return ShapeFunctionText(spec) + BoxSuffix(spec.Box, GeometryBox.BorderBox);
    }

    // The same for shape-outside, whose reference box is the margin box when none is written (CSS Shapes 1 §6.1).
    internal static string ShapeOutsideText(ClipPathSpec spec) =>
        spec.Kind != ClipPathKind.Shape ? spec.Text : ShapeFunctionText(spec) + BoxSuffix(spec.Box, GeometryBox.MarginBox);

    private static string OffsetPathText(OffsetPathSpec spec)
    {
        string box = BoxSuffix(spec.Box, GeometryBox.BorderBox);
        switch (spec.Kind)
        {
            case OffsetPathKind.Ray:
            {
                var sb = new StringBuilder("ray(").Append(CssText.Number(spec.RayDegrees)).Append("deg");
                if (spec.RaySize != RaySizeKind.ClosestSide)
                {
                    sb.Append(' ').Append(StyleComputer.RaySizeWord(spec.RaySize));
                }

                sb.Append(spec.RayContain ? " contain" : string.Empty);
                if (spec.At is { } at)
                {
                    sb.Append(" at ").Append(ShapeText.Position(at));
                }

                return sb.Append(')').Append(box).ToString();
            }

            case OffsetPathKind.Rect or OffsetPathKind.Xywh when spec.Lengths is { Length: 4 }:
                return RectText(spec.Kind == OffsetPathKind.Xywh, spec.Lengths, spec.Radii) + box;
            default:
                return spec.Clip is { } clip ? ShapeFunctionText(clip) + box : spec.Text;
        }
    }

    private static string BoxSuffix(GeometryBox box, GeometryBox initial) => box == initial ? string.Empty : box switch
    {
        GeometryBox.BorderBox => " border-box",
        GeometryBox.PaddingBox => " padding-box",
        GeometryBox.ContentBox => " content-box",
        GeometryBox.MarginBox => " margin-box",
        GeometryBox.FillBox => " fill-box",
        GeometryBox.StrokeBox => " stroke-box",
        GeometryBox.ViewBox => " view-box",
        _ => " half-border-box",
    };

    // rect() and xywh() compute to inset() (CSS Shapes 1 §3.1); auto is the edge of the reference box.
    private static string RectText(bool xywh, Length[] n, Length[] radii)
    {
        string[] sides = xywh
            ? [n[1].ToCss(), ShapeText.FromFarEdge(n[0], n[2]), ShapeText.FromFarEdge(n[1], n[3]), n[0].ToCss()]
            : [n[0].IsAuto ? "0%" : n[0].ToCss(), n[1].IsAuto ? "0%" : ShapeText.FromFarEdge(n[1]), n[2].IsAuto ? "0%" : ShapeText.FromFarEdge(n[2]), n[3].IsAuto ? "0%" : n[3].ToCss()];
        return "inset(" + SidesText(sides) + RoundText(radii) + ")";
    }

    // CSS Borders 4 section 7: a box that is the default where it stands is left out (half-border-box for a single shape, border-box and
    // padding-box for two), and two shapes that are alike on the border box or the half-border box are written once, as Chrome writes them.
    internal static string BorderShapeText(ClipPathSpec outer, ClipPathSpec? inner)
    {
        string first = ShapeFunctionText(outer);
        if (inner is null)
        {
            return first + BoxSuffix(outer.Box, GeometryBox.HalfBorderBox);
        }

        string second = ShapeFunctionText(inner);
        if (first == second && outer.Box == inner.Box && outer.Box is GeometryBox.BorderBox or GeometryBox.HalfBorderBox)
        {
            return first + BoxSuffix(outer.Box, GeometryBox.HalfBorderBox);
        }

        return first + BoxSuffix(outer.Box, GeometryBox.BorderBox) + " " + second + BoxSuffix(inner.Box, GeometryBox.PaddingBox);
    }

    // The shape function without its reference box. Its lengths are written unzoomed (CSS Viewport 1 section 4.1), so the caller must not unzoom the text again.
    private static string ShapeFunctionText(ClipPathSpec spec)
    {
        switch (spec.Shape)
        {
            case ShapeKind.Inset:
                return "inset(" + Sides(spec.Lengths) + RoundText(spec.Radii) + ")";
            case ShapeKind.Rect or ShapeKind.Xywh when spec.Lengths.Length == 4:
                return RectText(spec.Shape == ShapeKind.Xywh, spec.Lengths, spec.Radii);
            case ShapeKind.Circle:
            case ShapeKind.Ellipse:
            {
                bool circle = spec.Shape == ShapeKind.Circle;
                string radius = circle
                    ? spec.RadiusKeyX == 1 ? string.Empty : RadiusText(spec, 0)
                    : spec.RadiusKeyX == 1 && spec.RadiusKeyY == 1 ? string.Empty : RadiusText(spec, 0) + " " + RadiusText(spec, 1);

                // A position that was written stays, even when it is the default centre (Chrome writes `at 50% 50%`).
                return ShapeText.Round(circle, radius, spec.Center, spec.CenterGiven);
            }

            case ShapeKind.Polygon:
            {
                var sb = new StringBuilder("polygon(").Append(spec.EvenOdd ? "evenodd" : string.Empty);
                if (spec.PolygonRound > 0)
                {
                    sb.Append(spec.EvenOdd ? " round " : "round ").Append(CssText.Px(spec.PolygonRound));
                }

                sb.Append(spec.EvenOdd || spec.PolygonRound > 0 ? ", " : string.Empty);
                for (int i = 0; i + 1 < spec.Points.Length; i += 2)
                {
                    sb.Append(i > 0 ? ", " : string.Empty).Append(spec.Points[i].ToCss()).Append(' ').Append(spec.Points[i + 1].ToCss());
                }

                return sb.Append(')').ToString();
            }

            case ShapeKind.Path when spec.PathData is not null:
                return "path(" + (spec.EvenOdd ? "evenodd, \"" : "\"") + PathDataParser.Absolute(spec.PathData) + "\")";
            default:
                // shape() is written by its parser, box included.
                string text = CssText.UnscaleText(spec.Text);
                int end = text.LastIndexOf(')');
                return end < 0 ? text : text[..(end + 1)];
        }
    }

    private static string RadiusText(ClipPathSpec spec, int axis)
    {
        byte key = axis == 0 ? spec.RadiusKeyX : spec.RadiusKeyY;
        return key switch
        {
            1 => "closest-side",
            2 => "farthest-side",
            3 => "closest-corner",
            4 => "farthest-corner",
            _ => spec.Lengths[axis].ToCss(),
        };
    }

    private static string SidesText(string[] four)
    {
        string t = four[0], r = four[1], b = four[2], l = four[3];
        if (l != r)
        {
            return t + " " + r + " " + b + " " + l;
        }

        if (b != t)
        {
            return t + " " + r + " " + b;
        }

        return r != t ? t + " " + r : t;
    }

    // Eight lengths, horizontal then vertical radius of each corner: "round h-list [/ v-list]".
    private static string RoundText(Length[] radii)
    {
        if (radii.Length != 8)
        {
            return string.Empty;
        }

        string[] h = [radii[0].ToCss(), radii[2].ToCss(), radii[4].ToCss(), radii[6].ToCss()];
        string[] vv = [radii[1].ToCss(), radii[3].ToCss(), radii[5].ToCss(), radii[7].ToCss()];
        string hs = SidesText(h), vs = SidesText(vv);
        return hs is "0px" or "0%" && vs is "0px" or "0%" ? string.Empty : " round " + hs + (hs == vs ? string.Empty : " / " + vs);
    }
}
