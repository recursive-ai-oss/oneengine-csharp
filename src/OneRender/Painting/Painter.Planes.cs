using System.Numerics;
using OneRender.Layout;
using OneRender.Style;

namespace OneRender.Painting;

// CSS Transforms 2 §4.1.2: planes of a 3D rendering context that cross, or overlap in a cycle, have no order as wholes. The list keeps the
// order of their centres and, only when that order is wrong somewhere, gives every plane of the context its depth, so that a backend can
// order them point by point.
public sealed partial class Painter
{
    private const int PartPlane = 59;
    private const int MaxCrossingPlanes = 64;
    private const double SameDepth = 1.0 / 16;

    private PlaneDepth[] _planeData = new PlaneDepth[64];
    private PlaneShape[] _planeShapes = [];
    private int _planeSets;

    // A plane as the screen shows it: the corners of its border box and its depth there.
    private struct PlaneShape
    {
        public Vector2 P0, P1, P2, P3;
        public double A, B, C;
        public bool Seen;
    }

    // The planes of one context, back to front by their centres.
    private void OrderCrossingPlanes(ReadOnlySpan<int> planes)
    {
        int n = planes.Length;
        if (n > MaxCrossingPlanes)
        {
            return;
        }

        if (_planeShapes.Length < n)
        {
            _planeShapes = new PlaneShape[MaxCrossingPlanes];
        }

        for (int i = 0; i < n; i++)
        {
            if (!TryShape(planes[i], out _planeShapes[i]))
            {
                return;
            }
        }

        if (!AnyOutOfOrder(_planeShapes.AsSpan(0, n)))
        {
            return;
        }

        int set = ++_planeSets;
        for (int i = 0; i < n; i++)
        {
            int rank = 0;
            for (int k = 0; k < n; k++)
            {
                // Tree order, which fragment numbers follow.
                rank += planes[k] < planes[i] ? 1 : 0;
            }

            ref readonly PlaneShape s = ref _planeShapes[i];
            _planeData[planes[i]] = new PlaneDepth((float)s.A, (float)s.B, (float)s.C, set, rank);
        }
    }

    // False when the set cannot be ordered point by point: a corner behind the viewer, or a plane that reads what is under it, which a
    // layer of its own would cut off.
    private bool TryShape(int f, out PlaneShape shape)
    {
        shape = default;
        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(f)).Values;
        if (!v.BackdropFilter.IsNone || v.MixBlendMode != BlendMode.Normal)
        {
            return false;
        }

        if (!ThreeDimensional.Accumulated(this, f, out Matrix4x4 m))
        {
            m = Matrix4x4.Identity;
        }

        Rect bb = _tree.BorderBoxOf(f);
        double x0 = _absX[f], y0 = _absY[f], x1 = x0 + bb.Width, y1 = y0 + bb.Height;
        if (!Project(in m, x0, y0, out shape.P0) || !Project(in m, x1, y0, out shape.P1) || !Project(in m, x1, y1, out shape.P2) || !Project(in m, x0, y1, out shape.P3))
        {
            return false;
        }

        // A depth of A·X + B·Y + C over the projected X and Y equals z / w for every point (x, y) of the plane when
        // [M11 M12 M14; M21 M22 M24; M41 M42 M44] (A, B, C) = (M13, M23, M43). There is no such plane for one seen edge-on.
        double a = m.M11, b = m.M12, c = m.M14, d = m.M21, e = m.M22, g = m.M24, h = m.M41, i = m.M42, j = m.M44;
        double det = (a * ((e * j) - (g * i))) - (b * ((d * j) - (g * h))) + (c * ((d * i) - (e * h)));
        if (!(Math.Abs(det) > 1e-9))
        {
            return true;
        }

        double p = m.M13, q = m.M23, r = m.M43;
        shape.A = ((p * ((e * j) - (g * i))) - (b * ((q * j) - (g * r))) + (c * ((q * i) - (e * r)))) / det;
        shape.B = ((a * ((q * j) - (g * r))) - (p * ((d * j) - (g * h))) + (c * ((d * r) - (q * h)))) / det;
        shape.C = ((a * ((e * r) - (q * i))) - (b * ((d * r) - (q * h))) + (p * ((d * i) - (e * h)))) / det;
        if (!(Math.Abs(shape.A) < 1e9 && Math.Abs(shape.B) < 1e9 && Math.Abs(shape.C) < 1e9))
        {
            return false;
        }

        // Transforms 2 §4.1.5: a plane that is not drawn crosses nothing.
        shape.Seen = !ShowsNothing(f, in v, f != _planeRoot[f]);
        return true;
    }

    private static bool Project(in Matrix4x4 m, double x, double y, out Vector2 at)
    {
        double w = (x * m.M14) + (y * m.M24) + m.M44;
        double px = ((x * m.M11) + (y * m.M21) + m.M41) / w, py = ((x * m.M12) + (y * m.M22) + m.M42) / w;
        at = new Vector2((float)px, (float)py);
        return w > 1e-6 && Math.Abs(px) < 1e9 && Math.Abs(py) < 1e9;
    }

    // True when some later plane is farther than an earlier one somewhere both cover.
    private static bool AnyOutOfOrder(ReadOnlySpan<PlaneShape> shapes)
    {
        // Two convex quadrilaterals overlap in at most eight corners.
        Span<Vector2> overlap = stackalloc Vector2[16];
        Span<Vector2> scratch = stackalloc Vector2[16];
        Span<Vector2> other = stackalloc Vector2[4];
        for (int i = 0; i < shapes.Length; i++)
        {
            ref readonly PlaneShape under = ref shapes[i];
            for (int k = i + 1; under.Seen && k < shapes.Length; k++)
            {
                ref readonly PlaneShape over = ref shapes[k];
                if (!over.Seen)
                {
                    continue;
                }

                overlap[0] = under.P0;
                overlap[1] = under.P1;
                overlap[2] = under.P2;
                overlap[3] = under.P3;
                other[0] = over.P0;
                other[1] = over.P1;
                other[2] = over.P2;
                other[3] = over.P3;
                int count = Cut(overlap, scratch, other);
                if (Math.Abs(Area(overlap[..count])) < 0.25)
                {
                    continue;
                }

                foreach (Vector2 p in overlap[..count])
                {
                    if ((under.A * p.X) + (under.B * p.Y) + under.C - ((over.A * p.X) + (over.B * p.Y) + over.C) > SameDepth)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // Cuts the quadrilateral in the first four places of `polygon` to the inside of the convex `by`; returns how many corners are left.
    private static int Cut(Span<Vector2> polygon, Span<Vector2> scratch, ReadOnlySpan<Vector2> by)
    {
        int count = 4;
        double turn = Math.Sign(Area(by));
        for (int e = 0; e < 4 && count > 0; e++)
        {
            Vector2 a = by[e], edge = by[(e + 1) & 3] - a;
            int kept = 0;
            for (int i = 0; i < count && kept < scratch.Length - 1; i++)
            {
                Vector2 p = polygon[i], q = polygon[(i + 1) % count];
                double sp = turn * (((double)edge.X * (p.Y - a.Y)) - ((double)edge.Y * (p.X - a.X)));
                double sq = turn * (((double)edge.X * (q.Y - a.Y)) - ((double)edge.Y * (q.X - a.X)));
                if (sp >= 0)
                {
                    scratch[kept++] = p;
                }

                if ((sp > 0 && sq < 0) || (sp < 0 && sq > 0))
                {
                    scratch[kept++] = Vector2.Lerp(p, q, (float)(sp / (sp - sq)));
                }
            }

            scratch[..kept].CopyTo(polygon);
            count = kept;
        }

        return count;
    }

    private static double Area(ReadOnlySpan<Vector2> polygon)
    {
        double twice = 0;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 p = polygon[i] - polygon[0], q = polygon[(i + 1) % polygon.Length] - polygon[0];
            twice += ((double)p.X * q.Y) - ((double)p.Y * q.X);
        }

        return twice / 2;
    }
}
