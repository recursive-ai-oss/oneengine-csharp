using System.Globalization;
using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

/// <summary>
/// Interpolation of two SVG path strings as CSS does it (CSS Shapes 2 and Motion Path 1, "path() interpolation"): every command is made
/// absolute but keeps its letter, two paths interpolate when their letters agree one by one, and each argument interpolates on its own.
/// The strings are ones the path parser accepted.
/// </summary>
internal static class PathInterpolation
{
    // Longer paths are not interpolated.
    public const int MaxLength = 1 << 16;

    /// <summary>True when both paths have the same commands in the same order.</summary>
    public static bool Matches(string a, string b)
    {
        List<SvgPathCommands.Command> x = SvgPathCommands.Absolute(a), y = SvgPathCommands.Absolute(b);
        if (x.Count != y.Count)
        {
            return false;
        }

        for (int i = 0; i < x.Count; i++)
        {
            if (x[i].Letter != y[i].Letter)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The path at progress <paramref name="t"/> between two paths that <see cref="Matches"/> accepted.</summary>
    public static string Mix(string a, string b, double t)
    {
        List<SvgPathCommands.Command> x = SvgPathCommands.Absolute(a), y = SvgPathCommands.Absolute(b);
        var sb = new StringBuilder();
        for (int i = 0; i < x.Count && i < y.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            sb.Append(x[i].Letter);
            double[] from = x[i].Arguments, to = y[i].Arguments;
            for (int k = 0; k < from.Length; k++)
            {
                double value = from[k] + ((to[k] - from[k]) * t);
                if (x[i].Letter == 'A' && k is 3 or 4)
                {
                    value = value > 0 ? 1 : 0; // the arc flags are zero or one
                }

                sb.Append(' ').Append(CssText.Number(double.IsFinite(value) ? value : 0));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// The same path as the start point and commands of a <c>shape()</c>, in pixels times <paramref name="zoom"/>, for interpolating the
    /// two functions with each other (CSS Shapes 2, "Interpolating the shape() Function"). Null when the path has more than
    /// <paramref name="max"/> commands or does not start with a move.
    /// </summary>
    public static ShapeCommand[]? ToShape(string data, double zoom, int max, out PositionSpec from)
    {
        from = PositionSpec.Origin;
        List<SvgPathCommands.Command> path = SvgPathCommands.Read(data, absolute: false);
        if (path.Count == 0 || path.Count > max + 1 || path[0].Letter != 'M')
        {
            return null;
        }

        Length Px(double v) => Length.FromPx(v * zoom);
        from = new PositionSpec(new PositionAxis(Px(path[0].Arguments[0]), false), new PositionAxis(Px(path[0].Arguments[1]), false));
        var result = new ShapeCommand[path.Count - 1];
        for (int i = 0; i < result.Length; i++)
        {
            (char letter, double[] v) = path[i + 1];
            bool by = char.IsAsciiLetterLower(letter);
            char upper = char.ToUpperInvariant(letter);
            byte origin = by ? (byte)1 : (byte)0;
            Length x = v.Length == 0 ? Length.Zero : Px(v[^(upper is 'H' or 'V' ? 1 : 2)]), y = v.Length == 0 ? Length.Zero : Px(v[^1]);
            result[i] = upper switch
            {
                'M' => new ShapeCommand { Op = ShapeOp.Move, By = by, X = x, Y = y },
                'L' => new ShapeCommand { Op = ShapeOp.Line, By = by, X = x, Y = y },
                'H' => new ShapeCommand { Op = ShapeOp.HLine, By = by, X = x, Y = x },
                'V' => new ShapeCommand { Op = ShapeOp.VLine, By = by, X = y, Y = y },
                'C' => new ShapeCommand { Op = ShapeOp.Curve, By = by, X = x, Y = y, C1X = Px(v[0]), C1Y = Px(v[1]), C2X = Px(v[2]), C2Y = Px(v[3]), HasC2 = true, C1From = origin, C2From = origin },
                'Q' => new ShapeCommand { Op = ShapeOp.Curve, By = by, X = x, Y = y, C1X = Px(v[0]), C1Y = Px(v[1]), C1From = origin },
                'S' => new ShapeCommand { Op = ShapeOp.Smooth, By = by, X = x, Y = y, C2X = Px(v[0]), C2Y = Px(v[1]), HasC2 = true, C2From = origin },
                'T' => new ShapeCommand { Op = ShapeOp.Smooth, By = by, X = x, Y = y },
                'A' => new ShapeCommand { Op = ShapeOp.Arc, By = by, X = x, Y = y, RadiusX = Px(v[0]), RadiusY = Px(v[1]), RadiusPair = v[0] != v[1], RotateDegrees = v[2], Large = v[3] != 0, Clockwise = v[4] != 0 },
                _ => new ShapeCommand { Op = ShapeOp.Close },
            };
        }

        return result;
    }
}
