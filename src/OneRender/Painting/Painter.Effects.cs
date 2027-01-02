using System.Globalization;
using System.Numerics;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Text;
using OneRender.Tree;

namespace OneRender.Painting;

// Transforms, filters, clip-path, masks, blending and inline SVG. The scopes of one element nest, outermost first:
//   transform > group (opacity, blend mode, isolation) > mask > clip-path > filter > the element's own painting
// which is the order Filter Effects 1 §3 and Masking 1 §5 give (filter, then clip, then mask, then opacity).
public sealed partial class Painter
{
    private const byte FxTransform = 1;
    private const byte FxMask = 2;
    private const byte FxClip = 4;
    private const byte FxFilter = 8;
    private const byte FxHidden = 16;
    private const byte FxClipGroup = 64;

    private const int PartTransform = 20;
    private const int PartMask = 21;
    private const int PartMaskLayer = 22;
    private const int PartClipPath = 23;
    private const int PartFilter = 24;
    private const int PartBackdrop = 25;
    private const int PartHidden = 26;
    private const int PartSvg = 27;
    private const int PartHostScope = 32;
    private const int PartClipProperty = 35;
    private const int PartClampClip = 47;

    private FilterOp[] _ops = new FilterOp[DisplayList.MaxFilterOps];
    private readonly List<FilterReference> _filterRefs = [];
    private readonly PathBuffer _fxPath = new();
    private readonly PathBuffer _scratchPath = new();
    private bool _clipViaMask;

    // ------------------------------------------------------------------ transform

    // Far outside any surface or page, and still a matrix that can be inverted.
    private static readonly Matrix4x4 OutOfSight = Matrix4x4.CreateTranslation(-16_777_216f, -16_777_216f, 0f);

    // Pushes the box's transform (and the parent's perspective) and, first, its backdrop filter. Returns the Fx bit.
    private byte EnterTransform(int f, in ComputedValues v)
    {
        byte fx = 0;
        if (!_boxes.Make(_tree.BoxOf(f)).IsTransformable)
        {
            return fx;
        }

        int parent = ThreeDimensional.ParentOf(this, f);
        bool participates = _planeRoot[f] > 0 && _planeRoot[f] != f;
        if (v.CreatesTransformContext || participates || (parent >= 0 && _boxes.Make(_tree.BoxOf(parent)).Values.Perspective > 0))
        {
            bool has = ComputeBoxMatrix(f, in v, out Matrix4x4 m, out Matrix4x4? own);
            // Too deep inside projections the list drops this matrix's perspective (see DisplayList.PushTransform3D), so it is planar there too.
            bool planar = !(m.M14 != 0f || m.M24 != 0f) || _list.DropsPerspective;
            if (has && (!MatrixFitsList(in m, planar) || (planar && !(m.M44 > 0f))))
            {
                // Without perspective the plane maps with a constant w; a w at or below zero puts it behind the viewer, so nothing is drawn.
                // A matrix the list cannot store (a non-finite or beyond-1e9 entry, as a scale of 5 on a box a billion pixels wide gives)
                // maps the box to coordinates no device can show: it is not drawn either, instead of failing the paint.
                _list.PushClipRect(Id2(f, PartHidden, 0), RectF.Empty);
                _scopes++;
                return FxHidden;
            }

            if (has && ScopeRoom(1))
            {
                ItemId tid = Id2(f, PartTransform, 0);
                bool nothing = ShowsNothing(f, in v, participates, own);
                // An animated box that shows nothing for now (a scale of zero, a turned back face) keeps its items and is drawn where no view reaches,
                // so that the host patches it back into view by its matrix alone, with no scope to take out.
                if (nothing && v.AnimatesTransform && m.M14 == 0f && m.M24 == 0f)
                {
                    m = OutOfSight;
                    nothing = false;
                }

                _list.PushTransform3D(tid, m);
                _scopes++;
                fx |= FxTransform;
                if (v.AnimatesTransform)
                {
                    // The host may patch this matrix in place while an animation runs (see PatchAnimated).
                    AddAnimEntry(PatchAnimTransformKind, f, tid);
                    _patch[_patchCount - 1].LastX = m.M14 != 0f || m.M24 != 0f ? 1f : 0f;
                    // Whether the items below are under an empty clip, which a patch of the matrix does not add or take away.
                    _patch[_patchCount - 1].LastY = nothing ? 1f : 0f;
                }

                if (nothing && _scopes < MaxScopes)
                {
                    // Transforms 2 §4.1.5: a box whose back faces the viewer is not painted, nor is one whose own transform cannot be inverted
                    // (Transforms 1 §6); an empty clip hides what is in its plane.
                    _list.PushClipRect(Id2(f, PartHidden, 0), RectF.Empty);
                    _scopes++;
                    fx |= FxHidden;
                }
            }
        }

        return fx;
    }

    // computed is the box's own matrix when the caller already has it.
    private bool ShowsNothing(int f, in ComputedValues v, bool participates, Matrix4x4? computed = null)
    {
        Matrix4x4 own = computed.GetValueOrDefault();
        if (v.HasTransform && (computed is not null || ComputeRawBoxMatrix(f, in v, out own)) && own.GetDeterminant() == 0f)
        {
            return true;
        }

        if (!v.BackfaceHidden)
        {
            return false;
        }

        bool has = participates ? ThreeDimensional.Accumulated(this, f, out Matrix4x4 m) : ComputeRawBoxMatrix(f, in v, out m);
        return has && ThreeDimensional.FacesAway(in m);
    }

    // Whether PushTransform3D / PatchTransform3D accept the matrix: every entry finite and within the list's coordinate range and, when it
    // is stored as a planar transform (no perspective), the entries divided by M44 as well.
    private static bool MatrixFitsList(in Matrix4x4 m, bool planar)
    {
        const float Limit = 1e9f;
        ReadOnlySpan<float> e = [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];
        foreach (float x in e)
        {
            if (!float.IsFinite(x) || Math.Abs(x) > Limit)
            {
                return false;
            }
        }

        if (!planar)
        {
            return true;
        }

        float w = m.M44;
        return w > 0f && float.IsFinite((m.M11 + m.M12 + m.M21 + m.M22 + m.M41 + m.M42) / w)
            && Math.Abs(m.M11 / w) <= Limit && Math.Abs(m.M12 / w) <= Limit && Math.Abs(m.M21 / w) <= Limit && Math.Abs(m.M22 / w) <= Limit
            && Math.Abs(m.M41 / w) <= Limit && Math.Abs(m.M42 / w) <= Limit;
    }

    // The matrix the box is drawn through, in root space, flattened onto its containing plane (Transforms 2 §4): for a participant in a 3D
    // rendering context the accumulated matrix, since participants are drawn beside each other and not inside their ancestors' scopes;
    // otherwise the box's own transform followed by its parent's perspective. False when the box has neither.
    private bool ComputeBoxMatrix(int f, in ComputedValues v, out Matrix4x4 m) => ComputeBoxMatrix(f, in v, out m, out _);

    // own is the box's own matrix, when computing m went through it.
    private bool ComputeBoxMatrix(int f, in ComputedValues v, out Matrix4x4 m, out Matrix4x4? own)
    {
        bool has;
        own = null;
        if (_planeRoot[f] > 0 && _planeRoot[f] != f)
        {
            has = ThreeDimensional.Accumulated(this, f, out m);
        }
        else
        {
            has = ComputeRawBoxMatrix(f, in v, out m);
            own = has ? m : null;
            int p = ThreeDimensional.ParentOf(this, f);
            if (p >= 0 && ((IBoxMatrixSource)this).ChildPerspective(p, out Matrix4x4 perspective))
            {
                m = has ? m * perspective : perspective;
                has = true;
            }
        }

        if (has)
        {
            m = ThreeDimensional.Flatten(in m);
        }

        return has;
    }

    FragmentTree IBoxMatrixSource.Fragments => _tree;

    BoxTree IBoxMatrixSource.Boxes => _boxes;

    bool IBoxMatrixSource.OwnMatrix(int fragment, out Matrix4x4 m)
    {
        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(fragment)).Values;
        m = Matrix4x4.Identity;
        return v.HasTransform && _boxes.Make(_tree.BoxOf(fragment)).IsTransformable && ComputeRawBoxMatrix(fragment, in v, out m);
    }

    bool IBoxMatrixSource.ChildPerspective(int fragment, out Matrix4x4 m)
    {
        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(fragment)).Values;
        Rect bb = _tree.BorderBoxOf(fragment);
        double x = _absX[fragment], y = _absY[fragment];
        if (_scroll is not null && v.IsScrollContainer)
        {
            // Transforms 2 section 5: the origin stays with the box while its content, where the matrix lives, scrolls under it.
            ScrollRange range = ScrollRange.Of(_tree, fragment, in v);
            x += range.ClampX(_scroll.RequestedX(_tree.Boxes, _tree.BoxOf(fragment)));
            y += range.ClampY(_scroll.RequestedY(_tree.Boxes, _tree.BoxOf(fragment)));
        }

        return TransformGeometry.Perspective(in v, new RectF(C(x), C(y), C(bb.Width), C(bb.Height)), out m);
    }

    private bool ComputeRawBoxMatrix(int f, in ComputedValues v, out Matrix4x4 m)
    {
        Rect bb = _tree.BorderBoxOf(f);
        var border = new RectF(C(_absX[f]), C(_absY[f]), C(bb.Width), C(bb.Height));
        Insets bw = _tree.BorderOf(f);
        Insets pd = _tree.PaddingOf(f);
        var content = new RectF(
            C(_absX[f] + bw.Left + pd.Left),
            C(_absY[f] + bw.Top + pd.Top),
            C(Math.Max(0, bb.Width - bw.Left - bw.Right - pd.Left - pd.Right)),
            C(Math.Max(0, bb.Height - bw.Top - bw.Bottom - pd.Top - pd.Bottom)));
        MotionContext motion = v.HasOffsetPath ? MotionContextOf(f, in v) : default;
        return TransformGeometry.Compute(in v, in border, in content, in motion, _motionScratch, out m);
    }

    private void AddAnimEntry(byte kind, int f, ItemId id)
    {
        int k = AddEntry(kind, _tree.BoxOf(f), id.Value);
        _patch[k].Fragment = f;
    }

    // ------------------------------------------------------------------ mask, clip-path, filter

    private byte EnterFx(int f, in ComputedValues v, byte fx)
    {
        if (v.Mask.HasImages && _scopes < MaxScopes - 2 - MaskSpec.MaxLayers)
        {
            BoxGeometry g = GeometryOf(f, in v);
            if (PaintMask(f, in v, in g))
            {
                fx |= FxMask;
            }
        }

        if (v.ClipPath.Kind != ClipPathKind.None && _scopes < MaxScopes - 1)
        {
            BoxGeometry g = GeometryOf(f, in v);

            // Masking 1 §5.1: an inline box split over lines is clipped by one path, placed against its first fragment. A change to
            // that fragment then moves the clip of the others, which no patch of the list would see.
            if (v.Display.Outside == OuterDisplay.Inline && v.Display.Inside == InnerDisplay.Flow
                && _tree.BoxOf(f) is >= 0 and int inline && _tree.FirstFragmentOfBox(inline) is >= 0 and int head && head != f)
            {
                g = GeometryOf(head, in v);
                _noPatch = true;
            }

            _clipViaMask = false;
            if (PushClipPathScope(f, in v, in g))
            {
                fx |= _clipViaMask ? FxClipMask : FxClip;

                // Masking 1 §5.1: the clip applies to what the element renders as a whole. Where it cuts the border off (the padding or content
                // box), clipping each drawing on its own lets the border under a child show through the antialiased edge, so they are grouped
                // first. The choice follows the element's own style alone: a patch of its content must not change it. A filter already makes a layer.
                if (!_clipViaMask && v.Filter.IsNone && v.ClipPath.Kind == ClipPathKind.Box
                    && v.ClipPath.Box is GeometryBox.PaddingBox or GeometryBox.ContentBox or GeometryBox.FillBox
                    && g.Border != g.Padding && _list[_list.Count - 1].Kind != ItemKind.PushClipRect && ScopeRoom(1))
                {
                    _list.PushGroup(Id2(f, PartClipPath, 1), 1f);
                    _scopes++;
                    fx |= FxClipGroup;
                }
            }
        }

        if (!v.Filter.IsNone && ScopeRoom(1))
        {
            int n = FillOps(in v, v.Filter, out PaintColor _, f);
            if (n > 0)
            {
                _list.PushFilter(Id2(f, PartFilter, 0), _ops.AsSpan(0, n), CollectionsMarshalSpan(_filterRefs));
                _scopes++;
                fx |= FxFilter;
            }
        }

        return fx;
    }

    private void ExitFx(byte fx)
    {
        if ((fx & FxFilter) != 0)
        {
            _list.PopFilter();
            _scopes--;
        }

        if ((fx & FxClipGroup) != 0)
        {
            _list.PopGroup();
            _scopes--;
        }

        if ((fx & FxClip) != 0)
        {
            _list.PopClip();
            _scopes--;
        }

        if ((fx & FxClipMask) != 0)
        {
            _list.PopMask();
            _scopes--;
        }

        if ((fx & FxMask) != 0)
        {
            _list.PopMask();
            _scopes--;
        }
    }

    private void ExitTransform(byte fx)
    {
        if ((fx & FxHidden) != 0)
        {
            _list.PopClip();
            _scopes--;
        }

        if ((fx & FxTransform) != 0)
        {
            _list.PopTransform();
            _scopes--;
        }
    }

    // Filter Effects 1 §5: resolves the computed functions into list operations. Returns the count; url() references are dropped.
    private int FillOps(in ComputedValues v, FilterSpec spec, out PaintColor cur, int f = -1)
    {
        _filterRefs.Clear();
        cur = new PaintColor(v.Color.R, v.Color.G, v.Color.B, v.Color.A);
        int n = 0;
        foreach (FilterFunction fn in spec.Functions)
        {
            FilterOpKind kind;
            switch (fn.Kind)
            {
                case FilterKind.Url:
                    if (f >= 0 && BarsReferenceFilter(f))
                    {
                        continue;
                    }

                    if (f >= 0 && n < _ops.Length && TryFilterReference(f, in v, fn.Url, out FilterReference reference))
                    {
                        _ops[n++] = new FilterOp(FilterOpKind.Url, _filterRefs.Count);
                        _filterRefs.Add(reference);
                    }
                    else
                    {
                        Diagnostics.Add(DiagnosticKind.Unsupported, "filter: url() does not name a <filter> of an inline svg in this document, so the reference is ignored");
                    }

                    continue;
                case FilterKind.Blur:
                    _ops[n++] = new FilterOp(FilterOpKind.Blur, (float)Math.Min(fn.Amount, DisplayList.MaxBlur));
                    continue;
                case FilterKind.DropShadow:
                    _ops[n++] = new FilterOp(FilterOpKind.DropShadow, C(fn.OffsetX), C(fn.OffsetY), (float)Math.Min(fn.Amount, DisplayList.MaxBlur), ToColor(fn.Color, cur));
                    continue;
                default:
                    kind = (FilterOpKind)(int)fn.Kind;
                    _ops[n++] = new FilterOp(kind, (float)fn.Amount);
                    continue;
            }
        }

        return n;
    }

    // A url() filter's running time depends on the pixels it reads, so one over a frame of another origin is left out. The frame may
    // navigate without this element changing, so what it decides is never patched in place.
    private bool BarsReferenceFilter(int f)
    {
        if (_frames is null)
        {
            return false;
        }

        Box box = _boxes.Make(_tree.BoxOf(f));
        if (box.Kind != BoxKind.Replaced)
        {
            return false;
        }

        _noPatch = true;
        return _frames.ShowsCrossOriginContent(box.Node);
    }

    private static ReadOnlySpan<FilterReference> CollectionsMarshalSpan(List<FilterReference> list) => list.Count == 0 ? default : list.ToArray();

    // Filter Effects 1 §4.2 and §15.1: a url(#id) names a <filter> element. Its region is resolved against the filtered element's border
    // box (the reference box), and the user-space origin of the filter is that box's top-left corner.
    private bool TryFilterReference(int f, in ComputedValues v, string? url, out FilterReference reference)
    {
        reference = default;
        Tree.StyledTree? tree = _boxes.Make(_tree.BoxOf(f)).Node.Tree;
        Tree.FilterDef? def = null;
        if (url is not { Length: > 1 } || tree is null)
        {
            return false;
        }

        if (url[0] == '#')
        {
            if (!tree.FilterDefs.TryGetValue(url[1..], out def))
            {
                return false;
            }
        }
        else if (!TryDataFilter(url, out def))
        {
            int hash = url.IndexOf('#', StringComparison.Ordinal);
            if (hash < 0 || tree.ReferencedSvg?.Invoke(url, ImageRequestKind.Default) is not { } file || !file.FilterDefs.TryGetValue(url[(hash + 1)..], out def))
            {
                return false;
            }
        }

        BoxGeometry g = GeometryOf(f, in v);
        RectF border = g.Border;
        if (_boxes.Make(_tree.BoxOf(f)).Kind == BoxKind.Inline)
        {
            border = InlineBounds(f, in v, border);
        }

        // The bounding box the region's fractions refer to is the box together with what its descendants paint outside it, including
        // their own transforms (a filter sees the whole group it filters).
        RectF box = def.UserSpace ? border : InkBox(f, border);
        double w = box.Width, h = box.Height;
        // The region's offset is relative to the origin handed to the rasterizer, which is the corner of the bounding box (the box
        // itself for userSpaceOnUse), so the markup keeps the plain offset and only the page-space rectangle adds the corner.
        double x = FilterUnit(def.X, def.UserSpace, def.FontSize, w, -0.1 * w);
        double y = FilterUnit(def.Y, def.UserSpace, def.FontSize, h, -0.1 * h);
        double rw = FilterUnit(def.Width, def.UserSpace, def.FontSize, w, 1.2 * w);
        double rh = FilterUnit(def.Height, def.UserSpace, def.FontSize, h, 1.2 * h);
        if (!(rw > 0) || !(rh > 0))
        {
            // Filter Effects 1 §15.1: a zero-sized region disables the element's rendering; modelled as an empty region.
            rw = rh = 0;
        }

        string markup = string.Concat("<filter x=\"", F(x), "\" y=\"", F(y), "\" width=\"", F(rw), "\" height=\"", F(rh), "\" filterUnits=\"userSpaceOnUse\"", def.Markup.Substring(7));
        if (!SvgFits(markup))
        {
            return false;
        }

        var region = new RectF(C(box.X + x), C(box.Y + y), C(rw), C(rh));
        reference = new FilterReference(markup, region, box.X, box.Y, C(box.Width), C(box.Height)) { Pictures = SvgPictureArray(markup) };
        return true;

        static string F(double d) => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    private readonly Dictionary<string, Tree.FilterDef?> _dataFilters = new(StringComparer.Ordinal);
    private const int MaxDataFilters = 64;

    // A filter in a data address, read once per address.
    private bool TryDataFilter(string url, out Tree.FilterDef def)
    {
        if (!_dataFilters.TryGetValue(url, out Tree.FilterDef? found))
        {
            found = Tree.DataFilter.TryParse(url, out Tree.FilterDef parsed) ? parsed : null;
            if (_dataFilters.Count < MaxDataFilters)
            {
                _dataFilters[url] = found;
            }
        }

        def = found!;
        return found is not null;
    }

    private readonly List<int> _inkFragments = [];
    private readonly List<Matrix4x4> _inkMatrices = [];
    private const int MaxInkNodes = 1 << 16;

    // The union of a box and the boxes of its descendants, each mapped through the transforms between it and the box. Descendants of a box
    // that clips are not looked at: what they paint outside it is not painted at all.
    // The box of an inline element is the union of its pieces on every line (CSS Transforms 1 section 2 defines the bounding box so),
    // so each piece is filtered in the same region and a blur is not cut off between the lines.
    private RectF InlineBounds(int f, in ComputedValues v, RectF border)
    {
        double x0 = border.X, y0 = border.Y, x1 = border.X + border.Width, y1 = border.Y + border.Height;
        int pieces = 0;
        for (int p = _tree.FirstFragmentOfBox(_tree.BoxOf(f)); p >= 0 && pieces < MaxInkNodes; p = _tree.NextFragmentOfBox(p), pieces++)
        {
            RectF r = GeometryOf(p, in v).Border;
            x0 = Math.Min(x0, r.X);
            y0 = Math.Min(y0, r.Y);
            x1 = Math.Max(x1, r.X + r.Width);
            y1 = Math.Max(y1, r.Y + r.Height);
        }

        return new RectF(C(x0), C(y0), C(x1 - x0), C(y1 - y0));
    }

    private RectF InkBox(int f, RectF border)
    {
        double x0 = border.X, y0 = border.Y, x1 = border.X + border.Width, y1 = border.Y + border.Height;
        if ((_flags[f] & FlagClips) == 0)
        {
            _inkFragments.Clear();
            _inkMatrices.Clear();
            for (int c = _tree.FirstChildOf(f); c >= 0; c = _tree.NextSiblingOf(c))
            {
                _inkFragments.Add(c);
                _inkMatrices.Add(Matrix4x4.Identity);
            }

            int visited = 0;
            while (_inkFragments.Count > 0 && ++visited < MaxInkNodes)
            {
                int last = _inkFragments.Count - 1;
                int d = _inkFragments[last];
                Matrix4x4 acc = _inkMatrices[last];
                _inkFragments.RemoveAt(last);
                _inkMatrices.RemoveAt(last);
                if ((FragmentKind)_tree.KindOf(d) == FragmentKind.Box)
                {
                    Box b = _boxes.Make(_tree.BoxOf(d));
                    ref readonly ComputedValues dv = ref b.Values;
                    Rect bb = _tree.BorderBoxOf(d);
                    if (dv.CreatesTransformContext && ComputeBoxMatrix(d, in dv, out Matrix4x4 m))
                    {
                        acc = m * acc;
                    }

                    if (bb.Width > 0 && bb.Height > 0)
                    {
                        float ax = C(_absX[d]), ay = C(_absY[d]), aw = C(bb.Width), ah = C(bb.Height);
                        ReadOnlySpan<Vector2> corners = [new(ax, ay), new(ax + aw, ay), new(ax, ay + ah), new(ax + aw, ay + ah)];
                        foreach (Vector2 c in corners)
                        {
                            Vector2 t = Vector2.Transform(c, acc);
                            if (float.IsFinite(t.X) && float.IsFinite(t.Y))
                            {
                                x0 = Math.Min(x0, t.X);
                                y0 = Math.Min(y0, t.Y);
                                x1 = Math.Max(x1, t.X);
                                y1 = Math.Max(y1, t.Y);
                            }
                        }
                    }

                    if ((_flags[d] & FlagClips) != 0)
                    {
                        continue;
                    }
                }

                for (int c = _tree.FirstChildOf(d); c >= 0; c = _tree.NextSiblingOf(c))
                {
                    _inkFragments.Add(c);
                    _inkMatrices.Add(acc);
                }
            }
        }

        return new RectF(C(x0), C(y0), C(x1 - x0), C(y1 - y0));
    }

    // One filter region component (Filter Effects 1 §15.1; CSS Values 4 §10 for calc()). A length is converted to px (em from the filter's
    // font size) and a number or px length is a fraction of the box in bounding-box units, a user-space length otherwise. A percentage is
    // a fraction of the box in bounding-box units, and of the box extent in user-space units (the viewport the spec names is not known
    // to the painter). A calc() of sums and differences of such terms, with products and quotients by numbers, is evaluated; anything
    // else is invalid and the default applies.
    private static double FilterUnit(string? text, bool userSpace, double fontSize, double extent, double fallback)
    {
        if (text is null)
        {
            return fallback;
        }

        ReadOnlySpan<char> t = text.AsSpan().Trim();
        if (t.Length > 7 && t[..5].Equals("calc(", StringComparison.OrdinalIgnoreCase) && t[^1] == ')')
        {
            t = t[5..^1];
        }

        double total = 0, term = 0;
        int sign = 1, pos = 0;
        bool haveTerm = false;
        char op = '+';
        while (true)
        {
            while (pos < t.Length && t[pos] == ' ')
            {
                pos++;
            }

            if (pos >= t.Length)
            {
                break;
            }

            // A number with an optional unit.
            int start = pos;
            if (t[pos] is '+' or '-')
            {
                pos++;
            }

            while (pos < t.Length && (char.IsAsciiDigit(t[pos]) || t[pos] == '.' || t[pos] is 'e' or 'E' && pos + 1 < t.Length && (char.IsAsciiDigit(t[pos + 1]) || t[pos + 1] is '-' or '+')))
            {
                pos += t[pos] is 'e' or 'E' ? 2 : 1;
            }

            if (!double.TryParse(t[start..pos], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d))
            {
                return fallback;
            }

            int us = pos;
            while (pos < t.Length && char.IsAsciiLetter(t[pos]))
            {
                pos++;
            }

            bool percent = false;
            if (pos < t.Length && t[pos] == '%')
            {
                percent = true;
                pos++;
            }

            ReadOnlySpan<char> unit = t[us..pos];
            if (percent)
            {
                d = userSpace ? d / 100.0 * extent : d / 100.0;
            }
            else if (unit.Length == 0 || unit.Equals("px", StringComparison.OrdinalIgnoreCase))
            {
            }
            else if (unit.Equals("em", StringComparison.OrdinalIgnoreCase) || unit.Equals("rem", StringComparison.OrdinalIgnoreCase))
            {
                d *= fontSize;
            }
            else
            {
                return fallback;
            }

            if (haveTerm && (op is '*' or '/'))
            {
                term = op == '*' ? term * d : (d == 0 ? double.NaN : term / d);
                haveTerm = true;
            }
            else
            {
                total += sign * term;
                term = d;
                haveTerm = true;
                sign = op == '-' ? -1 : 1;
            }

            while (pos < t.Length && t[pos] == ' ')
            {
                pos++;
            }

            if (pos >= t.Length)
            {
                break;
            }

            op = t[pos];
            if (op is not ('+' or '-' or '*' or '/'))
            {
                return fallback;
            }

            pos++;
        }

        total += sign * term;
        if (!double.IsFinite(total) || !haveTerm)
        {
            return fallback;
        }

        // Number and px terms were summed without a unit; in bounding-box units they are fractions of the box.
        return userSpace ? total : total * extent;
    }

    // Filter Effects 2 §2: the filtered backdrop is painted before the element, under its border-box shape.
    private void PaintBackdropFilter(int f, in ComputedValues v, int through)
    {
        int n = FillOps(in v, v.BackdropFilter, out _, f);
        if (n == 0)
        {
            return;
        }

        BoxGeometry g = GeometryOf(f, in v);
        if (!g.Border.IsEmpty)
        {
            if (g.Shape != 0 && _scopes < MaxScopes)
            {
                // The backdrop is clipped to the shaped border box.
                PushShapeClip(f, in g, EdgeKind.Border, Id2(f, PartShapeClip, 0x20));
                _list.BackdropFilter(Id2(f, PartBackdrop, 0), g.Border, CornerRadii.Zero, _ops.AsSpan(0, n), through, CollectionsMarshalSpan(_filterRefs));
                _list.PopClip();
                return;
            }

            _list.BackdropFilter(Id2(f, PartBackdrop, 0), g.Border, g.BorderRadii, _ops.AsSpan(0, n), through, CollectionsMarshalSpan(_filterRefs));
        }
    }

    // ------------------------------------------------------------------ clip-path

    // Masking 1 §5.1: for an element with a CSS layout box, fill-box is the content box and stroke-box and view-box are the border box.
    private RectF ReferenceBox(GeometryBox box, int f, in ComputedValues v, in BoxGeometry g, out CornerRadii radii)
    {
        switch (box)
        {
            case GeometryBox.PaddingBox:
                radii = g.PaddingRadii;
                return g.Padding;
            case GeometryBox.ContentBox:
            case GeometryBox.FillBox:
                radii = g.ContentRadii;
                return g.Content;
            case GeometryBox.ViewBox when _boxes.TryForeignFrame(_tree.BoxOf(f), out BoxTree.ForeignFrame ff):
                // SVG 2 §13.5: a foreignObject's view-box is its svg's viewport, which is not its own box.
                radii = CornerRadii.Zero;
                return new RectF(C(g.Border.X + ff.OriginX), C(g.Border.Y + ff.OriginY), C(ff.ViewportWidth), C(ff.ViewportHeight));
            case GeometryBox.MarginBox:
                {
                    int p = _tree.ParentOf(f);
                    double cbW = _vw;
                    if (p >= 0 && (FragmentKind)_tree.KindOf(p) == FragmentKind.Box)
                    {
                        Rect pb = _tree.BorderBoxOf(p);
                        cbW = Math.Max(0, pb.Width - _tree.BorderOf(p).Horizontal - _tree.PaddingOf(p).Horizontal);
                    }

                    double mt = MarginOf(v.MarginTop, cbW), mr = MarginOf(v.MarginRight, cbW), mb = MarginOf(v.MarginBottom, cbW), ml = MarginOf(v.MarginLeft, cbW);
                    RectF b = g.Border;
                    // Borders 4 §3.9.4.2: a margin box takes the outset-adjusted radii a shadow spread does, so a square corner stays
                    // square and a corner small against the margin does not become disproportionately round. A negative margin
                    // takes its length off the radius.
                    CornerRadii br = g.BorderRadii;
                    double cov(float rx, float ry) => b.Width > 0 && b.Height > 0 ? 2 * Math.Min(rx / b.Width, ry / b.Height) : 0;
                    static float Grow(double coverage, float r, double m) => r > 0f ? C(Math.Max(0, CornerContour.AdjustedDimension(coverage, r, m))) : 0f;
                    double tl = cov(br.TopLeftX, br.TopLeftY), tr = cov(br.TopRightX, br.TopRightY), bre = cov(br.BottomRightX, br.BottomRightY), bl = cov(br.BottomLeftX, br.BottomLeftY);
                    radii = br.IsZero ? CornerRadii.Zero : new CornerRadii(
                        Grow(tl, br.TopLeftX, ml), Grow(tl, br.TopLeftY, mt), Grow(tr, br.TopRightX, mr), Grow(tr, br.TopRightY, mt),
                        Grow(bre, br.BottomRightX, mr), Grow(bre, br.BottomRightY, mb), Grow(bl, br.BottomLeftX, ml), Grow(bl, br.BottomLeftY, mb));
                    return new RectF(C(b.X - ml), C(b.Y - mt), C(Math.Max(0, b.Width + ml + mr)), C(Math.Max(0, b.Height + mt + mb)));
                }

            default:
                radii = g.BorderRadii;
                return g.Border;
        }
    }

    private bool PushClipPathScope(int f, in ComputedValues v, in BoxGeometry g)
    {
        ClipPathSpec cp = v.ClipPath;
        ItemId id = Id2(f, PartClipPath, 0);
        if (cp.Kind == ClipPathKind.Reference)
        {
            return PushClipReference(f, cp, in g, id);
        }

        RectF r = ReferenceBox(cp.Box, f, in v, in g, out CornerRadii radii);
        if (cp.Box is not (GeometryBox.MarginBox or GeometryBox.ViewBox))
        {
            r = WholeBoxOf(f, in v, cp.Box switch
            {
                GeometryBox.PaddingBox => BackgroundBoxKind.PaddingBox,
                GeometryBox.ContentBox or GeometryBox.FillBox => BackgroundBoxKind.ContentBox,
                _ => BackgroundBoxKind.BorderBox,
            }, r);
        }

        if (cp.Kind == ClipPathKind.Box)
        {
            if (g.Shape == 1 && cp.Box != GeometryBox.ViewBox)
            {
                // corner-shape follows the box edge the reference box sits on.
                _shC.Clear();
                RectPath(f, in g, EdgeKind.Border, in r, _shC);
                _list.PushClipPath(id, _shC);
            }
            else if (radii.IsZero)
            {
                _list.PushClipRect(id, r);
            }
            else
            {
                _list.PushClipRoundedRect(id, r, radii);
            }

            _scopes++;
            return true;
        }

        double w = r.Width, h = r.Height;
        switch (cp.Shape)
        {
            case ShapeKind.Inset:
            case ShapeKind.Rect:
            case ShapeKind.Xywh:
                {
                    double bx, by, bw, bh;
                    if (cp.Shape == ShapeKind.Inset)
                    {
                        double t = cp.Lengths[0].ResolveOr(h, 0), rt = cp.Lengths[1].ResolveOr(w, 0), b = cp.Lengths[2].ResolveOr(h, 0), l = cp.Lengths[3].ResolveOr(w, 0);
                        // CSS Shapes 1 §3.1.1: insets that add up to more than the box are reduced in proportion (Backgrounds 3 §4.5).
                        if (l + rt > w && l + rt > 0)
                        {
                            double k = w / (l + rt);
                            l *= k;
                            rt *= k;
                        }

                        if (t + b > h && t + b > 0)
                        {
                            double k = h / (t + b);
                            t *= k;
                            b *= k;
                        }

                        bx = r.X + l;
                        by = r.Y + t;
                        bw = Math.Max(0, w - l - rt);
                        bh = Math.Max(0, h - t - b);
                    }
                    else if (cp.Shape == ShapeKind.Rect)
                    {
                        // auto is 0 for top and left, 100% for right and bottom; right and bottom are floored by left and top.
                        double t = cp.Lengths[0].IsAuto ? 0 : cp.Lengths[0].ResolveOr(h, 0), l = cp.Lengths[3].IsAuto ? 0 : cp.Lengths[3].ResolveOr(w, 0);
                        double rt = cp.Lengths[1].IsAuto ? w : cp.Lengths[1].ResolveOr(w, 0), b = cp.Lengths[2].IsAuto ? h : cp.Lengths[2].ResolveOr(h, 0);
                        rt = Math.Max(rt, l);
                        b = Math.Max(b, t);
                        bx = r.X + l;
                        by = r.Y + t;
                        bw = rt - l;
                        bh = b - t;
                    }
                    else
                    {
                        bx = r.X + cp.Lengths[0].ResolveOr(w, 0);
                        by = r.Y + cp.Lengths[1].ResolveOr(h, 0);
                        bw = Math.Max(0, cp.Lengths[2].ResolveOr(w, 0));
                        bh = Math.Max(0, cp.Lengths[3].ResolveOr(h, 0));
                    }

                    var box = new RectF(C(bx), C(by), C(bw), C(bh));
                    if (cp.Radii.Length == 8)
                    {
                        Length[] q = cp.Radii;
                        var cr = new CornerRadii(
                            C(q[0].ResolveOr(w, 0)), C(q[1].ResolveOr(h, 0)), C(q[2].ResolveOr(w, 0)), C(q[3].ResolveOr(h, 0)),
                            C(q[4].ResolveOr(w, 0)), C(q[5].ResolveOr(h, 0)), C(q[6].ResolveOr(w, 0)), C(q[7].ResolveOr(h, 0)));
                        _list.PushClipRoundedRect(id, box, cr);
                    }
                    else
                    {
                        _list.PushClipRect(id, box);
                    }

                    break;
                }

            case ShapeKind.Circle:
            case ShapeKind.Ellipse:
                {
                    double cx = r.X + cp.Center.X.Resolve(w), cy = r.Y + cp.Center.Y.Resolve(h);
                    double dl = cx - r.X, dr = r.Right - cx, dt = cy - r.Y, db = r.Bottom - cy;
                    double rx, ry;
                    if (cp.Shape == ShapeKind.Circle)
                    {
                        double rad;
                        if (cp.RadiusKeyX == 0)
                        {
                            // CSS Shapes 1 §3.1: a percentage radius refers to sqrt(w² + h²) / sqrt(2).
                            rad = cp.Lengths[0].ResolveOr(Math.Sqrt((w * w) + (h * h)) / Math.Sqrt(2), 0);
                        }
                        else
                        {
                            rad = RadialKeyword(cp.RadiusKeyX, dl, dr, dt, db, 2);
                        }

                        rx = ry = rad;
                    }
                    else
                    {
                        rx = cp.RadiusKeyX == 0 ? cp.Lengths[0].ResolveOr(w, 0) : RadialKeyword(cp.RadiusKeyX, dl, dr, dt, db, 0);
                        ry = cp.RadiusKeyY == 0 ? cp.Lengths[1].ResolveOr(h, 0) : RadialKeyword(cp.RadiusKeyY, dl, dr, dt, db, 1);
                    }

                    _fxPath.Clear();
                    AddEllipse(_fxPath, cx, cy, Math.Max(0, rx), Math.Max(0, ry));
                    _list.PushClipPath(id, _fxPath);
                    break;
                }

            case ShapeKind.Polygon:
                {
                    _fxPath.Clear();
                    BuildPolygon(cp, r, _fxPath);
                    _list.PushClipPath(id, _fxPath, cp.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
                    break;
                }

            default:
                {
                    _fxPath.Clear();
                    bool shaped = cp.Shape == ShapeKind.ShapeFunction;
                    if (shaped)
                    {
                        (double rw, double rh) = LaidOutSize(f, cp.Box, r);
                        BuildShapeFunction(cp, r, _scratchPath, _fxPath, rw, rh);
                    }

                    if ((!shaped && (cp.UsedPathData is null || !PathDataParser.Parse(cp.UsedPathData, _fxPath, r.X, r.Y, out _))) || _fxPath.VerbCount == 0)
                    {
                        _fxPath.Clear();
                        Diagnostics.Add(DiagnosticKind.InvalidValue, "clip-path: path() data could not be parsed");
                        return false;
                    }

                    _list.PushClipPath(id, _fxPath, cp.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
                    break;
                }
        }

        _scopes++;
        return true;
    }

    // The reference box as laid out, before its edges are snapped to pixels: what border-radius percentages are resolved against too.
    // A box that is not the element's own (a margin box, a view box, the whole of a sliced one) keeps the size given.
    private (double Width, double Height) LaidOutSize(int f, GeometryBox box, RectF drawn)
    {
        Rect bb = _tree.BorderBoxOf(f);
        double w = bb.Width, h = bb.Height;
        if (box is GeometryBox.PaddingBox or GeometryBox.ContentBox or GeometryBox.FillBox)
        {
            var border = _tree.BorderOf(f);
            w -= border.Horizontal;
            h -= border.Vertical;
            if (box != GeometryBox.PaddingBox)
            {
                var padding = _tree.PaddingOf(f);
                w -= padding.Horizontal;
                h -= padding.Vertical;
            }
        }

        return box is GeometryBox.MarginBox or GeometryBox.ViewBox || Math.Abs(w - drawn.Width) >= 1 || Math.Abs(h - drawn.Height) >= 1
            ? (drawn.Width, drawn.Height)
            : (Math.Max(0, w), Math.Max(0, h));
    }

    // Masking 1 §5.1: url(#id) to a <clipPath> of an inline svg. The shapes were flattened to one path when the document was read.
    private bool PushClipReference(int f, ClipPathSpec cp, in BoxGeometry g, ItemId id)
    {
        string? url = cp.Url;
        Tree.StyledTree? tree = _boxes.Make(_tree.BoxOf(f)).Node.Tree;
        int hash = url?.IndexOf('#', StringComparison.Ordinal) ?? -1;
        string key = hash >= 0 ? url!.Substring(hash + 1) : string.Empty;
        Dictionary<string, Tree.ClipPathDef>? clips = hash == 0 ? tree?.ClipPaths : hash > 0 ? tree?.ReferencedSvg?.Invoke(url!, ImageRequestKind.Default)?.ClipPaths : null;
        if (FindSvgDef(f, url, 1) is { } svgDef && (svgDef.Complex || clips is null || !clips.ContainsKey(key)))
        {
            return PushClipViaSvg(f, svgDef, url!, in g, in _boxes.Make(_tree.BoxOf(f)).Values, id);
        }

        // A clip path whose file is still loading is an empty one: nothing of the element shows until it is known.
        if (clips is null && hash > 0 && NotePendingSvg(tree, url!))
        {
            _list.PushClipRect(id, new RectF(g.Border.X, g.Border.Y, 0, 0));
            _scopes++;
            return true;
        }

        if (clips is null || key.Length == 0 || !clips.TryGetValue(key, out Tree.ClipPathDef? def))
        {
            Diagnostics.Add(DiagnosticKind.Unsupported, "clip-path: url() must name a <clipPath> in an inline svg of this document; it is ignored");
            return false;
        }

        RectF r = g.Border;
        _fxPath.Clear();
        bool ok;
        if (def.ObjectBoundingBox)
        {
            _scratchPath.Clear();
            ok = PathDataParser.Parse(def.PathData, _scratchPath, 0, 0, out _);
            ReadOnlySpan<byte> verbs = _scratchPath.Verbs;
            ReadOnlySpan<float> co = _scratchPath.Coords;
            int c = 0;
            for (int i = 0; i < verbs.Length; i++)
            {
                switch ((PathVerb)verbs[i])
                {
                    case PathVerb.Move: _fxPath.MoveTo(r.X + (co[c] * r.Width), r.Y + (co[c + 1] * r.Height)); c += 2; break;
                    case PathVerb.Line: _fxPath.LineTo(r.X + (co[c] * r.Width), r.Y + (co[c + 1] * r.Height)); c += 2; break;
                    case PathVerb.Quad:
                        _fxPath.QuadTo(r.X + (co[c] * r.Width), r.Y + (co[c + 1] * r.Height), r.X + (co[c + 2] * r.Width), r.Y + (co[c + 3] * r.Height));
                        c += 4;
                        break;
                    case PathVerb.Cubic:
                        _fxPath.CubicTo(r.X + (co[c] * r.Width), r.Y + (co[c + 1] * r.Height), r.X + (co[c + 2] * r.Width), r.Y + (co[c + 3] * r.Height),
                            r.X + (co[c + 4] * r.Width), r.Y + (co[c + 5] * r.Height));
                        c += 6;
                        break;
                    default: _fxPath.Close(); break;
                }
            }
        }
        else
        {
            // userSpaceOnUse on an HTML box: the origin is the box's top-left corner (Masking 1 §5.1).
            // CSS Viewport 1 section 4: its user units are zoomed with the element.
            double zoom = _boxes.Make(_tree.BoxOf(f)).Values.Zoom;
            // A foreignObject's user space starts at the svg's origin, not at the object's own corner (SVG 2 §13.5).
            float originX = r.X, originY = r.Y;
            if (_boxes.TryForeignFrame(_tree.BoxOf(f), out BoxTree.ForeignFrame ff))
            {
                originX += (float)ff.OriginX;
                originY += (float)ff.OriginY;
            }

            ok = PathDataParser.Parse(zoom == 1 ? def.PathData : PathDataParser.Scale(def.PathData, zoom), _fxPath, originX, originY, out _);
        }

        if (!ok || _fxPath.VerbCount == 0)
        {
            _fxPath.Clear();
            Diagnostics.Add(DiagnosticKind.InvalidValue, "clip-path: the <clipPath> has no usable shapes");
            return false;
        }

        _list.PushClipPath(id, _fxPath, def.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        _scopes++;
        return true;
    }

    private static void AddEllipse(PathBuffer p, double cx, double cy, double rx, double ry)
    {
        const double K = 0.5522847498307936;
        float x = C(cx), y = C(cy), a = C(rx), b = C(ry), ka = C(rx * K), kb = C(ry * K);
        p.MoveTo(x + a, y);
        p.CubicTo(x + a, y + kb, x + ka, y + b, x, y + b);
        p.CubicTo(x - ka, y + b, x - a, y + kb, x - a, y);
        p.CubicTo(x - a, y - kb, x - ka, y - b, x, y - b);
        p.CubicTo(x + ka, y - b, x + a, y - kb, x + a, y);
        p.Close();
    }

    // ------------------------------------------------------------------ mask

    // The positioning area of the mask layer being painted, when it is not one of the element's own boxes.
    private RectF? _layerOrigin;

    private bool PaintMask(int f, in ComputedValues v, in BoxGeometry g)
    {
        MaskSpec mask = v.Mask;
        int layers = Math.Min(mask.Images.Length, MaskSpec.MaxLayers);
        if (mask.Images.Length > layers)
        {
            Diagnostics.Add(DiagnosticKind.LimitExceeded, "mask-image: more than 16 layers; the rest are ignored");
        }

        PaintColor cur = new(v.Color.R, v.Color.G, v.Color.B, v.Color.A);
        ComputedValues layerValues = v;
        layerValues.Background = mask.AsBackground;
        _list.PushMask(Id2(f, PartMask, 0));
        _scopes++;
        // CSS Masking has the pictures and files of the layers requested with CORS: every lookup made for them says so.
        _requestKind = ImageRequestKind.Mask;
        if (MaskPending(f, mask, layers, v.ImageOrientationNone))
        {
            // An empty layer masks the whole element out.
            _list.PushMaskLayer(Id2(f, PartMaskLayer, 0), MaskLayerMode.Alpha, MaskCompositeOp.Add);
            _list.PopMaskLayer();
            _requestKind = ImageRequestKind.Default;
            return true;
        }

        for (int i = layers - 1; i >= 0; i--)
        {
            ImageSpec image = mask.Images[i];
            if (image.Kind == ImageSourceKind.None)
            {
                continue;
            }

            MaskModeKind mode = mask.Modes[i % mask.Modes.Length];
            MaskCompositeKind comp = mask.Composites[i % mask.Composites.Length];
            if (image.Kind == ImageSourceKind.Url && image.Url is { Length: > 0 } u && u.Contains('#', StringComparison.Ordinal) && !u.StartsWith("data:", StringComparison.Ordinal))
            {
                // Masking 1 §6.3: a <mask> element is its own mask layer; position, size, repeat, origin-clip are the element's own, and
                // mask-mode, when not match-source, overrides the element's mask-type.
                if (FindSvgDef(f, u, 2) is { } maskDef)
                {
                    BackgroundBoxKind originKind = mask.Origins[i % mask.Origins.Length];
                    ClipBoxOf(originKind is BackgroundBoxKind.NoClip ? BackgroundBoxKind.BorderBox : originKind, f, in v, in g, out RectF originBox, out _);
                    _list.PushMaskLayer(Id2(f, PartMaskLayer, i), MaskLayerMode.Alpha, (MaskCompositeOp)(int)comp);
                    _scopes++;
                    // What the mask element draws is the document's own content, not a file the mask names.
                    _requestKind = ImageRequestKind.Default;
                    EmitSvgReference(f, in v, maskDef, u, originBox, mode == MaskModeKind.Alpha ? "alpha" : mode == MaskModeKind.Luminance ? "luminance" : null, Id2(f, PartSvg, 2 + i));
                    _requestKind = ImageRequestKind.Mask;
                    _list.PopMaskLayer();
                    _scopes--;
                    continue;
                }

                // Masking 1 §6.3: a reference that is not a mask element counts as an image layer of transparent black; a file whose
                // fragment names something else is the image it is.
                if (u[0] == '#')
                {
                    Diagnostics.Add(DiagnosticKind.Unsupported, "mask-image: url(#id) does not name a <mask> of an inline svg of this document");
                }
            }

            _list.PushMaskLayer(Id2(f, PartMaskLayer, i), mode == MaskModeKind.Luminance ? MaskLayerMode.Luminance : MaskLayerMode.Alpha, (MaskCompositeOp)(int)comp);
            _scopes++;
            // SVG 2 §13.5: a foreignObject's view-box is its svg's viewport, not its own box.
            if ((mask.ViewBoxOrigins & (1u << (i % mask.Origins.Length))) != 0 && _boxes.TryForeignFrame(_tree.BoxOf(f), out _))
            {
                _layerOrigin = ReferenceBox(GeometryBox.ViewBox, f, in v, in g, out _);
            }

            PaintLayer(f, i, in layerValues, in g, image, cur, false, default);
            _layerOrigin = null;
            _list.PopMaskLayer();
            _scopes--;
        }

        _requestKind = ImageRequestKind.Default;
        return true;
    }

    // Masking 1 §7.1 says what a failed reference is, not a loading one. Showing the element with the layers that happen to be there would
    // flash content the mask is meant to hide, so one pending layer hides it all, whatever the compositing operators are.
    private bool MaskPending(int f, MaskSpec mask, int layers, bool storedOrientation)
    {
        bool pending = false;
        for (int i = 0; i < layers; i++)
        {
            if (mask.Images[i] is not { Kind: ImageSourceKind.Url, Url: { Length: > 0 } url })
            {
                continue;
            }

            if (url.Contains('#', StringComparison.Ordinal) && !url.StartsWith("data:", StringComparison.Ordinal))
            {
                if (FindSvgDef(f, url, 2) is not null || url[0] == '#')
                {
                    continue;
                }

                if (NotePendingSvg(_boxes.Make(_tree.BoxOf(f)).Node.Tree, url, ImageRequestKind.Mask))
                {
                    pending = true;
                    continue;
                }
            }

            // Every layer is asked for, so that a host which loads what it is asked for gets them all.
            ImageInfo info = default;
            bool supplied = _images is not null && Lookup(_images, url, storedOrientation, _requestKind, out info);
            NoteAsked(url, storedOrientation, supplied ? info : default, ownPicture: false);
            pending |= !supplied && NotePendingImage(url);
        }

        return pending;
    }

    // ------------------------------------------------------------------ inline SVG

    // HTML Standard §15.4.4 / SVG 2: the svg element is a replaced element; its content box is the viewport of the document.
    private readonly Dictionary<(string Markup, float Width, float Height, float Room), string> _svgOverflowCache = new();

    private readonly Dictionary<(string Markup, float Width, float Height, double Zoom), string> _svgZoomedCache = new();

    // CSS Viewport 1 §4: zoom scales the user units of an svg. A view box does that by itself; without one the viewport is the box divided
    // by the zoom, which a view box of that size says.
    private string ZoomedViewport(string markup, float width, float height, double zoom)
    {
        int tag = markup.IndexOf('>', StringComparison.Ordinal);
        if (tag < 0 || !markup.StartsWith("<svg", StringComparison.Ordinal) || markup.AsSpan(0, tag).Contains(" viewBox=", StringComparison.Ordinal))
        {
            return markup;
        }

        var key = (markup, width, height, zoom);
        if (!_svgZoomedCache.TryGetValue(key, out string? zoomed))
        {
            if (_svgZoomedCache.Count >= 64)
            {
                _svgZoomedCache.Clear();
            }

            zoomed = markup.Insert(4, string.Create(CultureInfo.InvariantCulture, $" viewBox=\"0 0 {width / zoom:R} {height / zoom:R}\""));
            _svgZoomedCache[key] = zoomed;
        }

        return zoomed;
    }

    private readonly Dictionary<(string Markup, Tree.SvgPercentTransform[] Transforms, float Width, float Height, double Zoom), string> _svgPercentCache = new();

    // CSS Transforms 1 section 6: percentages in a transform on an svg child are of its viewport, which is the box divided by the zoom.
    private string SizedPercentTransforms(string markup, float width, float height, double zoom)
    {
        if (Tree.SvgPercentTransforms.Of(markup) is not { } transforms)
        {
            return markup;
        }

        var key = (markup, transforms, width, height, zoom);
        if (!_svgPercentCache.TryGetValue(key, out string? sized))
        {
            if (_svgPercentCache.Count >= 64)
            {
                _svgPercentCache.Clear();
            }

            sized = Tree.SvgPercentTransforms.Resolve(markup, transforms, width / zoom, height / zoom);
            _svgPercentCache[key] = sized;
        }

        return sized;
    }

    // CSS sizes the viewport of an inline svg: its width and height attributes only hint at that size, and without a viewBox they
    // never scale the drawing (SVG 2 section 8.2). The backends scale a document with no viewBox from the size it states to the size
    // it is drawn at, as a picture is, so a root that states another size than its box is given the size of the box.
    private string SizedViewport(string markup, float width, float height)
    {
        int tag = markup.IndexOf('>', StringComparison.Ordinal);
        if (tag < 0 || !markup.StartsWith("<svg", StringComparison.Ordinal) || markup.AsSpan(0, tag).Contains(" viewBox=", StringComparison.Ordinal))
        {
            return markup;
        }

        bool otherWidth = StatesAnotherSize(markup.AsSpan(0, tag), " width=\"", width, out int widthAt, out int widthLength);
        bool otherHeight = StatesAnotherSize(markup.AsSpan(0, tag), " height=\"", height, out int heightAt, out int heightLength);
        if (!otherWidth && !otherHeight)
        {
            return markup;
        }

        var key = (markup, width, height, 1.0);
        if (!_svgZoomedCache.TryGetValue(key, out string? sized))
        {
            if (_svgZoomedCache.Count >= 64)
            {
                _svgZoomedCache.Clear();
            }

            sized = markup;
            string w = width.ToString("R", CultureInfo.InvariantCulture), h = height.ToString("R", CultureInfo.InvariantCulture);
            // The later of the two first, so the earlier keeps its place.
            bool widthFirst = widthAt < heightAt;
            sized = Replaced(sized, widthFirst ? heightAt : widthAt, widthFirst ? heightLength : widthLength, widthFirst ? h : w);
            sized = Replaced(sized, widthFirst ? widthAt : heightAt, widthFirst ? widthLength : heightLength, widthFirst ? w : h);
            _svgZoomedCache[key] = sized;
        }

        return sized;

        static string Replaced(string s, int at, int length, string value) => length == 0 ? s : string.Concat(s.AsSpan(0, at), value, s.AsSpan(at + length));
    }

    // Whether the start tag states a plain number for an attribute that is not the given size; where that number stands.
    private static bool StatesAnotherSize(ReadOnlySpan<char> tag, string opening, float size, out int at, out int length)
    {
        at = length = 0;
        int start = tag.IndexOf(opening, StringComparison.Ordinal);
        if (start < 0)
        {
            return false;
        }

        start += opening.Length;
        int end = tag[start..].IndexOf('"');
        if (end <= 0 || !float.TryParse(tag.Slice(start, end), NumberStyles.Float, CultureInfo.InvariantCulture, out float stated) || stated == size)
        {
            return false;
        }

        (at, length) = (start, end);
        return true;
    }

    // Documents marked for a backend to take the JPEG files they name as stored (image-orientation: none), made once per document.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, string> _svgAsStored = new();

    internal const string StoredOrientationMark = "<!--image-orientation:none-->";

    // What an inline svg's document says before its viewport is sized. A full paint and a patch write it the same way.
    private string? SvgText(string? markup, in ComputedValues v, float width, float height)
    {
        if (markup is null)
        {
            return null;
        }

        // Filled in first: what follows may add elements, and the transforms are held by element count.
        markup = SizedPercentTransforms(markup, width, height, v.Zoom);
        if (_fonts is TextFontProvider { Catalog.HasBlocked: true } text)
        {
            markup = text.Catalog.HideBlockedSvgText(markup);
        }

        if (v.ImageOrientationNone && markup.Contains("<image ", StringComparison.Ordinal))
        {
            markup = _svgAsStored.GetValue(markup, static m => m + StoredOrientationMark);
        }

        return markup;
    }

    private string SvgViewport(string markup, float width, float height, double zoom) =>
        zoom != 1 ? ZoomedViewport(markup, width, height, zoom) : SizedViewport(markup, width, height);

    private void PaintSvg(int f, Box box, in ComputedValues v, in BoxGeometry g)
    {
        string? markup = _boxes.DrawnMarkup(box.Node);
        markup = SvgText(SelectedSvg(box.Node, markup), in v, g.Content.Width, g.Content.Height);
        RectF cr = g.Content;
        if (cr.IsEmpty)
        {
            return;
        }

        if (string.IsNullOrEmpty(markup))
        {
            Diagnostics.Add(DiagnosticKind.Unsupported, "inline svg: the element could not be serialized (too large or too complex), so it is not drawn");
            return;
        }

        markup = SvgViewport(markup, cr.Width, cr.Height, v.Zoom);

        var cur = new PaintColor(v.Color.R, v.Color.G, v.Color.B, v.Color.A);
        // CSS Overflow 3 section 3: an svg element is replaced, so an axis is either visible or clipped at its overflow clip edge, which
        // overflow-clip-margin moves (Overflow 4 section 3.2). Corners round the clip only when both axes clip.
        // An svg element is atomic even as an inline, so paint containment applies to it (Containment 2 section 3.3).
        bool contained = (v.Contain & ContainParts.Paint) != 0 || v.ContentVisibility != ContentVisibilityKind.Visible;
        bool visibleX = v.OverflowX == OverflowKind.Visible && !contained;
        bool visibleY = v.OverflowY == OverflowKind.Visible && !contained;
        bool clip = !visibleX && !visibleY && (!g.ContentRadii.IsZero || g.Shape != 0) && _scopes < MaxScopes;
        if (clip)
        {
            PushContentClip(f, in g, cr, Id2(f, 10, 0));
            _scopes++;
        }

        // How far the clip edge lies outside the content box, left, top, right and bottom.
        double left = 0, top = 0, right = 0, bottom = 0;
        if (v.OverflowClipMarginPx != 0 || v.OverflowClipMarginBox != ClipMarginBoxKind.PaddingBox)
        {
            double px = v.OverflowClipMarginPx;
            Insets pad = v.OverflowClipMarginBox == ClipMarginBoxKind.ContentBox ? default : _tree.PaddingOf(f);
            Insets border = v.OverflowClipMarginBox == ClipMarginBoxKind.BorderBox ? _tree.BorderOf(f) : default;
            left = px + pad.Left + border.Left;
            top = px + pad.Top + border.Top;
            right = px + pad.Right + border.Right;
            bottom = px + pad.Bottom + border.Bottom;
        }

        // The svg element that is the whole document draws inside its own viewport, whatever overflow says.
        bool past = visibleX || visibleY || left > 0 || top > 0 || right > 0 || bottom > 0;
        double room = visibleX || visibleY ? SvgOverflow.MarginFor(cr.Width, cr.Height) : 0;
        room = Math.Min(Math.Max(room, Math.Max(Math.Max(left, right), Math.Max(top, bottom))), SvgOverflow.MaxMargin);
        if (past && !clip && box.Node.Index != 0 && room > 0 && (cr.Width + (2 * room)) * (cr.Height + (2 * room)) <= 4_000_000)
        {
            // The document paints outside its viewport, so the item covers a larger area around it.
            var key = (markup, cr.Width, cr.Height, (float)room);
            if (!_svgOverflowCache.TryGetValue(key, out string? wrapped))
            {
                if (_svgOverflowCache.Count >= 64)
                {
                    _svgOverflowCache.Clear();
                }

                wrapped = SvgOverflow.Wrap(markup, cr.Width, cr.Height, room);
                _svgOverflowCache[key] = wrapped;
            }

            float m = (float)room;
            if (SvgFits(wrapped))
            {
                // An axis that clips stops at its clip edge; a visible one runs to the edge of the larger area.
                bool edge = !(visibleX && visibleY) && _scopes < MaxScopes;
                if (edge)
                {
                    float x0 = cr.X - (visibleX ? m : (float)left), x1 = cr.X + cr.Width + (visibleX ? m : (float)right);
                    float y0 = cr.Y - (visibleY ? m : (float)top), y1 = cr.Y + cr.Height + (visibleY ? m : (float)bottom);
                    _list.PushClipRect(Id2(f, 10, 1), new RectF(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0)));
                    _scopes++;
                }

                ItemId drawing = Id2(f, PartSvg, 0);
                _list.SvgImage(drawing, new RectF(cr.X - m, cr.Y - m, cr.Width + (2 * m), cr.Height + (2 * m)), wrapped, cur, SvgPictures(wrapped));
                NoteMovingSvg(f, box, drawing, cr, m);
                if (edge)
                {
                    _list.PopClip();
                    _scopes--;
                }
            }
        }
        else if (SvgFits(markup))
        {
            ItemId drawing = Id2(f, PartSvg, 0);
            _list.SvgImage(drawing, cr, markup, cur, SvgPictures(markup));
            NoteMovingSvg(f, box, drawing, cr, 0);
        }

        if (clip)
        {
            _list.PopClip();
            _scopes--;
        }
    }

    // Whether the document of a hidden svg element can still draw something: it refers to a filter, or it gives visibility a value
    // that can show something somewhere (a property, an attribute or an animation of either). Under a hidden root, inherit and unset
    // only lead back to another value in the document. It errs towards true: any other wording counts. A missing document is passed on so that it is reported.
    private static bool MayShowWhenHidden(string? markup)
    {
        if (markup is null || markup.Contains("filter:", StringComparison.Ordinal) || markup.Contains("filter=", StringComparison.Ordinal))
        {
            return true;
        }

        const string Name = "visibility";
        for (int at = markup.IndexOf(Name, StringComparison.Ordinal); at >= 0; at = markup.IndexOf(Name, at + Name.Length, StringComparison.Ordinal))
        {
            ReadOnlySpan<char> value = markup.AsSpan(at + Name.Length).TrimStart(" \t\r\n:=\"'");
            if (!value.StartsWith("hidden", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("collapse", StringComparison.OrdinalIgnoreCase)
                && !value.StartsWith("inherit", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("unset", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // A display list holds at most DisplayList.MaxSvgChars of one document; a larger one is left out rather than failing the render.
    // A drawing whose elements can move is written down, so that a frame of it changes that item alone.
    private void NoteMovingSvg(int f, Box box, ItemId id, in RectF content, float margin)
    {
        StyledNode node = box.Node;
        if (node.IsNull || node.Tree is not { HasSvgMotion: true } tree || (tree.SvgNodesOf(node.Index) is not { Count: > 0 } && tree.SvgStateOf(node.Index) is null))
        {
            return;
        }

        int k = AddEntry(PatchAnimSvgKind, _tree.BoxOf(f), id.Value);
        _patch[k].Fragment = f;
        _patch[k].LastX = margin;
        _patch[k].MarginLeft = content.Width;
        _patch[k].MarginTop = content.Height;
    }

    private bool PatchSvg(RetainedDisplayList retained, in PatchEntry e, DamageRegion? damage)
    {
        Box box = _boxes.Make(e.Box);
        float width = (float)e.MarginLeft, height = (float)e.MarginTop;
        string? markup = SvgText(SelectedSvg(box.Node, _boxes.DrawnMarkup(box.Node)), in box.Values, width, height);
        if (string.IsNullOrEmpty(markup))
        {
            return false;
        }

        markup = SvgViewport(markup, width, height, box.Values.Zoom);
        if (e.LastX > 0)
        {
            markup = SvgOverflow.Wrap(markup, (float)e.MarginLeft, (float)e.MarginTop, e.LastX);
        }

        if (!SvgFits(markup))
        {
            return false;
        }

        return retained.Current.PatchSvg(new ItemId(e.Id), markup, SvgPictures(markup), damage);
    }

    private bool SvgFits(string markup)
    {
        if (markup.Length <= DisplayList.MaxSvgChars)
        {
            return true;
        }

        Diagnostics.Add(DiagnosticKind.LimitExceeded, "an SVG document over " + DisplayList.MaxSvgChars + " characters is not drawn");
        return false;
    }

    // SVG 2 §13.5: the part of an svg's drawing that comes after a foreignObject is drawn over it, in the svg's content box.
    private void PaintForeignTail(int f, string markup)
    {
        int host = _tree.ParentOf(f);
        if (host < 0 || (FragmentKind)_tree.KindOf(host) != FragmentKind.Box)
        {
            return;
        }

        ref readonly ComputedValues hv = ref _boxes.Make(_tree.BoxOf(host)).Values;
        BoxGeometry hg = GeometryOf(host, in hv);
        if (hg.Content.IsEmpty || (hv.Visibility != VisibilityKind.Visible && hv.Filter.IsNone && !MayShowWhenHidden(markup)) || !SvgFits(markup))
        {
            return;
        }

        markup = SvgViewport(SizedPercentTransforms(markup, hg.Content.Width, hg.Content.Height, hv.Zoom), hg.Content.Width, hg.Content.Height, hv.Zoom);
        _list.SvgImage(Id2(f, PartSvg, 8), hg.Content, markup, new PaintColor(hv.Color.R, hv.Color.G, hv.Color.B, hv.Color.A), SvgPictures(markup));
    }
}
