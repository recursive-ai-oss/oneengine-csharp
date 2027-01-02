using System.Numerics;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Interaction;

// 3D rendering contexts and perspective (CSS Transforms 2 sections 4 and 5) for hit testing: the same matrices and the same order of planes
// as the painter's.
public sealed partial class HitTester : IBoxMatrixSource
{
    // Made when a page first has a 3D rendering context.
    private int[] _planeRoot = [];
    private int[] _planeDepth = [];
    private bool _has3D;
    private PlaneOrder? _planeOrder;
    private Comparison<int>? _comparePlanes;

    FragmentTree IBoxMatrixSource.Fragments => _tree;

    BoxTree IBoxMatrixSource.Boxes => _boxes;

    bool IBoxMatrixSource.OwnMatrix(int fragment, out Matrix4x4 m)
    {
        m = Matrix4x4.Identity;
        Box box = _boxes.Make(_tree.BoxOf(fragment));
        return box.IsTransformable && box.Values.HasTransform && ComputeOwnTransform(fragment, out m);
    }

    bool IBoxMatrixSource.ChildPerspective(int fragment, out Matrix4x4 m)
    {
        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(fragment)).Values;
        Rect bb = _tree.BorderBoxOf(fragment);
        double x = _absX[fragment], y = _absY[fragment];
        if (_scroll is not null && v.IsScrollContainer)
        {
            ScrollOffset(fragment, out double sx, out double sy);
            x += sx;
            y += sy;
        }

        return TransformGeometry.Perspective(in v, new RectF((float)x, (float)y, (float)bb.Width, (float)bb.Height), out m);
    }

    // Whether anything but the element's own transform properties can move it: a perspective or a 3D rendering context above it.
    private bool MovedByParent(int fragment)
    {
        int p = ThreeDimensional.ParentOf(this, fragment);
        if (p < 0)
        {
            return false;
        }

        ref readonly ComputedValues pv = ref _boxes.Make(_tree.BoxOf(p)).Values;
        return pv.Perspective > 0 || pv.TransformStyle == TransformStyleKind.Preserve3D;
    }

    // The matrix from the fragment's space to the space of its containing plane, flattened. Hit testing undoes the chain of ancestors one
    // at a time, so a participant of a 3D rendering context gets its accumulated matrix with its parent's taken off.
    private bool ComputeTransform(int a, out Matrix4x4 m)
    {
        m = Matrix4x4.Identity;
        Box box = _boxes.Make(_tree.BoxOf(a));
        if (!box.IsTransformable)
        {
            return false;
        }

        int p = ThreeDimensional.ParentOf(this, a);
        if (ThreeDimensional.Participates(this, a))
        {
            bool own = ThreeDimensional.Accumulated(this, a, out Matrix4x4 mine);
            bool above = ThreeDimensional.Accumulated(this, p, out Matrix4x4 parents);
            if (!own && !above)
            {
                return false;
            }

            m = ThreeDimensional.RelativeToParent(in mine, in parents);
            return true;
        }

        bool has = box.Values.HasTransform && ComputeOwnTransform(a, out m);
        if (p >= 0 && ((IBoxMatrixSource)this).ChildPerspective(p, out Matrix4x4 perspective))
        {
            m = has ? m * perspective : perspective;
            has = true;
        }

        if (has)
        {
            m = ThreeDimensional.Flatten(in m);
        }

        return has;
    }

    // Transforms 2 section 4.1.5: an element whose back faces the viewer is not there to be hit. One that extends a 3D rendering context
    // still has participants that are.
    private bool HiddenBack(int a)
    {
        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(a)).Values;
        if (!v.BackfaceHidden || v.UsesPreserve3D)
        {
            return false;
        }

        bool has = ThreeDimensional.Participates(this, a) ? ThreeDimensional.Accumulated(this, a, out Matrix4x4 m) : ((IBoxMatrixSource)this).OwnMatrix(a, out m);
        return has && ThreeDimensional.FacesAway(in m);
    }

    // As the painter's: a participant paints beside the establishing element, at its z-order step, ordered by depth.
    private int JoinContext(int f, int z)
    {
        int root = ThreeDimensional.Root(this, f);
        if (root <= 0 || _planeRootZ(root) is not int rootZ)
        {
            return z;
        }

        if (_planeRoot.Length < _flags.Length)
        {
            Array.Resize(ref _planeRoot, _flags.Length);
            Array.Resize(ref _planeDepth, _flags.Length);
        }

        if (_planeRoot[root] == 0)
        {
            _planeRoot[root] = root;
            _planeDepth[root] = DepthOfPlane(root);
        }

        _planeRoot[f] = root;
        _planeDepth[f] = DepthOfPlane(f);
        return rootZ;
    }

    private int PlaneRootOf(int fragment) => fragment < _planeRoot.Length ? _planeRoot[fragment] : 0;

    private int? _planeRootZ(int root)
    {
        for (int k = _sortCount - 1; k >= 0; k--)
        {
            if (_sortFrags[k] == root)
            {
                return (int)((_sortKeys[k] >> 32) - 0x80000000L);
            }
        }

        return null;
    }

    private int DepthOfPlane(int f)
    {
        if (!ThreeDimensional.Accumulated(this, f, out Matrix4x4 m))
        {
            return 0;
        }

        Rect bb = _tree.BorderBoxOf(f);
        return ThreeDimensional.Depth(in m, _absX[f] + (bb.Width / 2), _absY[f] + (bb.Height / 2));
    }

    private void SortPlanes()
    {
        for (int start = 0, end = 1; end <= _sortCount; end++)
        {
            if (end == _sortCount || _sortKeys[end] != _sortKeys[start])
            {
                if (end - start > 1)
                {
                    _planeOrder ??= new PlaneOrder();
                    _planeOrder.Depth = _planeDepth;
                    _comparePlanes ??= _planeOrder.Compare;
                    _sortFrags.AsSpan(start, end - start).Sort(_comparePlanes);
                }

                start = end;
            }
        }
    }

    private int[] _hitPlane = [];
    private double[] _hitDepth = [];

    // Transforms 2 section 4.1.2: planes of one 3D rendering context that cross are in front in some places and behind in others, so the hits
    // at a point are ordered by the depth of each plane there. Hits on one plane, and on coplanar ones, keep their painting order.
    private void OrderPlaneHits(double x, double y, Span<HitResult> results, int found)
    {
        if (_hitPlane.Length < found)
        {
            _hitPlane = new int[Math.Max(found, WideHits)];
            _hitDepth = new double[_hitPlane.Length];
        }

        for (int i = 0; i < found; i++)
        {
            // The outermost context decides: a context nested in one of its planes moves with that plane. Within one context the plane is
            // the nearest participant's.
            int plane = -1;
            for (int f = results[i].Fragment.IsNull ? -1 : results[i].Fragment.Index; f >= 0; f = _tree.ParentOf(f))
            {
                // The box that establishes a context is a plane of it too, but it does not stand for the planes below it.
                if (PlaneRootOf(f) is var root and > 0 && (plane < 0 || (root != f && root != PlaneRootOf(plane))))
                {
                    plane = f;
                }
            }

            _hitPlane[i] = plane < 0 ? 0 : PlaneRootOf(plane);
            _hitDepth[i] = plane < 0 ? 0 : DepthAt(plane, x, y);
        }

        for (int i = 1; i < found; i++)
        {
            HitResult hit = results[i];
            int root = _hitPlane[i];
            double depth = _hitDepth[i];
            int j = i;
            while (j > 0 && root > 0 && _hitPlane[j - 1] == root && _hitDepth[j - 1] < depth)
            {
                results[j] = results[j - 1];
                _hitDepth[j] = _hitDepth[j - 1];
                j--;
            }

            results[j] = hit;
            _hitDepth[j] = depth;
        }
    }

    // The z at which the ray through a viewport point meets the participant's plane, in sixteenths of a pixel as for the painting order.
    private double DepthAt(int plane, double x, double y)
    {
        if (!ThreeDimensional.Accumulated(this, plane, out Matrix4x4 m) || !MapThrough(_effectParent[PlaneRootOf(plane)], x, y, out double qx, out double qy))
        {
            return 0;
        }

        // Find the (u, v) of the plane that the matrix takes to (qx, qy), then take its z.
        double a = m.M11 - (qx * m.M14), b = m.M21 - (qx * m.M24), c = (qx * m.M44) - m.M41;
        double d = m.M12 - (qy * m.M14), e = m.M22 - (qy * m.M24), g = (qy * m.M44) - m.M42;
        double det = (a * e) - (b * d);
        double u = ((c * e) - (b * g)) / det;
        double v = ((a * g) - (c * d)) / det;
        double w = (u * m.M14) + (v * m.M24) + m.M44;
        double z = ((u * m.M13) + (v * m.M23) + m.M43) / (w > 1e-6 ? w : 1);
        return double.IsFinite(z) ? Math.Round(z * 16) : 0;
    }
}
