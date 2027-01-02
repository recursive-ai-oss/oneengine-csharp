using System.Collections.Generic;
using OneRender.Forms;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Painting;

// Leaving out what a scroll container cannot show.
//
// A scroll container clips its content, so text and box decorations far outside its padding box never reach a pixel. In a list or a
// textarea of tens of thousands of lines nearly all of the content is that far out, and painting it is what a repaint costs. A paint
// therefore skips text and plain box decorations in a scroll container's content that lie more than one margin (a page height, at
// least 256 px) beyond the visible band, and records for the scroll entry how far from the position it was painted at it may move.
// Patching a scroll inside that margin only moves the content, as before; a scroll past it paints the list again from the last
// layout. What is skipped is only ever outside the clip, so a fresh paint at any scroll position shows the same pixels.
public sealed partial class Painter
{
    // What PatchScrollCore returns when a scroll left the margin the list was painted with.
    private const int CullExceeded = -2;

    private const double MinCullMargin = 256;

    // A culled unit larger than this is painted rather than searched for what reaches out of it.
    private const int MaxCulledSubtree = 512;

    // The boxes the last whole paint left out of an overflow clip of their containing block chain.
    private readonly List<int> _culledClipped = [];

    // Paints on this thread leave nothing out: what a test compares a culled paint against.
    [ThreadStatic]
    internal static bool DisableCulling;

    // Tests turn the reuse of the classification off to compare with a paint that makes it again.
    [ThreadStatic]
    internal static bool DisableReuse;

    private bool _cullOn;
    // Leaving out boxes outside their containing block's clip, which a table with collapsed borders elsewhere on the page does not stop.
    private bool _cullClippedOn;
    private bool _cullUsed;
    private int _cullEditFirst = -2;
    private FragmentTree? _cullTree;
    private RetainedDisplayList? _cullRetained;
    private int _cullVersion;
    private PaintOptions _cullOptions;

    // A positioned box paints after the scope of the box that scrolls it, under the same clip and scroll put around it again. What it holds
    // is culled against that band too, unless entering the box opened a scope that moves or groups the content once more.
    private void BeginHeldCull(int top)
    {
        ref Frame fr = ref _stack[top];
        if (fr.HeldEntry == 0 || fr.Scroll || fr.Group || fr.Outer || fr.FxOuter != 0 || fr.FxInner != 0 || fr.ClipProp || fr.ClampClip || fr.Plane
            || fr.Host || fr.PreUndo)
        {
            return;
        }

        BeginCull(top, fr.HeldScroller, fr.HeldEntry - 1);
    }

    // A scroll scope has just been entered: the band of content (in the scroller's own coordinates) that has to be painted.
    private void BeginCull(int top, int f, int k)
    {
        Rect bb = _tree.BorderBoxOf(f);
        Insets border = _tree.BorderOf(f);
        double clipTop = _absY[f] + border.Top;
        double clipBottom = _absY[f] + bb.Height - border.Bottom;
        double h = clipBottom - clipTop;
        float ty = _patch[k].LastY;
        if (!(h > 0) || !double.IsFinite(h) || !double.IsFinite(clipTop) || float.IsNaN(ty))
        {
            return;
        }

        double m = Math.Max(h, MinCullMargin);
        ref Frame fr = ref _stack[top];
        fr.CullOn = true;
        fr.CullEntry = k;
        fr.CullLo = clipTop - ty - m;
        fr.CullHi = clipBottom - ty + m;
        fr.CullMargin = m;
        fr.CullTy = ty;
    }

    // The innermost scroll scope around what is being painted, when nothing between moves or groups it (a transform or an effect
    // between would put the content somewhere the band does not describe), or -1.
    private int CullFrame(int top)
    {
        for (int k = top; k >= 0; k--)
        {
            ref Frame fr = ref _stack[k];
            if (fr.CullOn)
            {
                return k;
            }

            if (fr.Scroll || fr.Group || fr.Outer || fr.FxOuter != 0 || fr.FxInner != 0 || fr.ClipProp || fr.ClampClip || fr.PreClips > 0 || fr.Host)
            {
                return -1;
            }
        }

        return -1;
    }

    private bool Outside(int entry, ref Frame fr)
    {
        double y0 = _absY[entry];
        double h = _tree.BorderBoxOf(entry).Height;
        return double.IsFinite(y0) && double.IsFinite(h) && (y0 + h < fr.CullLo || y0 > fr.CullHi);
    }

    // The same for a box with its content: the extent its descendants overflow it by counts.
    private bool OutsideWithContent(int entry, ref Frame fr)
    {
        Rect ov = _tree.OverflowOf(entry);
        double h = _tree.BorderBoxOf(entry).Height;
        double y0 = _absY[entry] + Math.Min(0, ov.Y);
        double y1 = _absY[entry] + Math.Max(h, ov.Y + ov.Height);
        return double.IsFinite(y0) && double.IsFinite(y1) && (y1 < fr.CullLo || y0 > fr.CullHi);
    }

    // Shadows and glow reach this far beyond a box; the band's margin has to be more than that for leaving the box out to be invisible.
    private static bool ShadowsStayNear(ShadowList shadows)
    {
        foreach (ShadowSpec s in shadows.Items)
        {
            if (!(Math.Abs(s.OffsetX) + Math.Abs(s.OffsetY) + Math.Max(0, s.Blur) * 2 + Math.Abs(s.Spread) <= MinCullMargin / 2))
            {
                return false;
            }
        }

        return true;
    }

    private void NoteCull(ref Frame fr)
    {
        ref PatchEntry e = ref _patch[fr.CullEntry];
        e.CullMargin = fr.CullMargin;
        e.CullTy = fr.CullTy;
        _cullUsed = true;
    }

    private bool TryCullText(int entry, int top)
    {
        int k = CullFrame(top);
        if (k < 0 || !Outside(entry, ref _stack[k]))
        {
            return false;
        }

        Box box = _boxes.Make(_tree.BoxOf(entry));
        if (!ShadowsStayNear(box.Values.TextShadow) || (_hostEdit is not null && (entry == _hostCaretFragment || _tree.BoxOf(entry) == _hostCompBox)))
        {
            return false;
        }

        if (_edit is not null && _tree.BoxOf(entry) == _editTextBox)
        {
            // The selection slots sit in the first fragment of the edited text and the caret in the last.
            TextEditView e = _edit;
            TextGeometry g = EditGeometry(e.LineHeight > 0 ? e.LineHeight : box.Values.FontSize * 1.15);
            if (_cullEditFirst == -2)
            {
                _cullEditFirst = g.FirstTextFragment();
            }

            if (entry == _cullEditFirst || g.NextFragment(entry) < 0)
            {
                return false;
            }
        }

        NoteCull(ref _stack[k]);
        return true;
    }

    private bool TryCullBox(int entry, int top)
    {
        int k = CullFrame(top);
        if (k < 0 || !Outside(entry, ref _stack[k]))
        {
            return false;
        }

        Box box = _boxes.Make(_tree.BoxOf(entry));
        ref readonly ComputedValues v = ref box.Values;
        if (box.Kind is not (BoxKind.Container or BoxKind.Inline) || !ShadowsStayNear(v.BoxShadow) || v.HasOutline || v.Control != ControlKind.None
            || v.TextDecorationLine != TextDecorationLines.None || v.Position == PositionKind.Sticky || v.CreatesEffectContext || v.IsMulticol
            || box.Context is FormattingContext.Table or FormattingContext.TableCell || _tree.BoxOf(entry) == _editControlBox
            || (_hostEdit is not null && _tree.BoxOf(entry) == _hostEmptyBox))
        {
            return false;
        }

        NoteCull(ref _stack[k]);
        return true;
    }

    // A box that paints as a unit (an inline-block, a flex item, a button) with everything inside it, left out when all of it is outside the band.
    private bool TryCullAtomic(int entry, int top)
    {
        int k = CullFrame(top);
        // An atomic box may hold the caret of the host being edited.
        if (k < 0 || _hostEdit is not null || (_flags[entry] & (FlagStackingContext | FlagAtomic)) != FlagAtomic || !OutsideWithContent(entry, ref _stack[k]))
        {
            return false;
        }

        Box box = _boxes.Make(_tree.BoxOf(entry));
        ref readonly ComputedValues v = ref box.Values;
        if (box.Kind is not (BoxKind.Container or BoxKind.Inline) || v.Position != PositionKind.Static || v.Opacity < 1.0 || v.CreatesEffectContext
            || !ShadowsStayNear(v.BoxShadow) || !ShadowsStayNear(v.TextShadow) || v.HasOutline || v.IsMulticol || IsTopLayer(entry) || _tree.HasTableBorders
            || box.Context is FormattingContext.Table or FormattingContext.TableCell || (_tree.BoxOf(entry) == _editControlBox && _edit is not null)
            || v.Control is not (ControlKind.None or ControlKind.Button or ControlKind.ButtonInput or ControlKind.Checkbox or ControlKind.Radio))
        {
            return false;
        }

        NoteCull(ref _stack[k]);
        return true;
    }

    // False when a scroll entry moved further from its painted position than the margin its scope left content out for.
    private bool ScrollWithinCull()
    {
        for (int k = 0; k < _patchCount; k++)
        {
            ref PatchEntry e = ref _patch[k];
            if (e.CullMargin > 0 && e.Kind == PatchScrollKind)
            {
                ComputeEntry(k, out _, out float ty);
                if (Math.Abs((double)ty - e.CullTy) > e.CullMargin)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Paints the list again from the layout of the last paint, which a scroll past the margin needs.
    private int RepaintForScroll(RetainedDisplayList retained)
    {
        if (_cullTree is not { } tree || !ReferenceEquals(_cullRetained, retained) || _trimmed)
        {
            return -1;
        }

        // A repaint in place after the whole paint left the list showing a later layout of the same tree, which the journal records.
        bool journaled = tree.Version != _cullVersion && _journalValid && ReferenceEquals(_journalRetained, retained) && ReferenceEquals(_journalTree, tree)
            && tree.Version == _journalVersion;
        if (tree.Version != _cullVersion && !journaled)
        {
            return -1;
        }

        PaintOptions options = journaled ? _journalOptions : _cullOptions;
        _reuseNext = !DisableReuse;
        Paint(tree, retained, in options);
        _reuseNext = false;
        ReportImages(retained.Current, options.Images, options.ViewportWidth, options.ViewportHeight);
        return retained.Current.Count;
    }

    // A box that paints as a unit and lies, with everything inside it, far outside an overflow clip of its containing block chain. A
    // positioned box paints after its containing block's scope, with the clips and scrolls of the chain put around it again, so the frames
    // above say nothing about it; left out, it costs neither those items nor its own. What its positioned descendants show is painted by
    // their own entries.
    private bool TryCullClipped(int entry)
    {
        if ((FragmentKind)_tree.KindOf(entry) != FragmentKind.Box || !ClippedAway(entry, asPainted: true, out int k, out double m, out float ty))
        {
            return false;
        }

        if (k >= 0)
        {
            _patch[k].CullMargin = m;
            _patch[k].CullTy = ty;
            _cullUsed = true;
        }

        _culledClipped.Add(entry);
        return true;
    }

    // Whether every box left out of the last whole paint is still out of sight in a tree as it is now. A patch repaints what changed and
    // moves what has items, so it cannot bring back a box that has none: one that moved, grew, lost its clip or gained a long shadow.
    // For two paired trees it runs once the records, the left-out boxes among them, stand at the new numbers.
    private bool CulledStayAway(FragmentTree fragments, LayoutDelta? delta, bool layoutRan, bool paired = false)
    {
        if (_culledClipped.Count == 0)
        {
            return true;
        }

        // Only a layout that keeps the fragments' numbers leaves the culled boxes known by them.
        if (!paired && (!ReferenceEquals(_journalTree, fragments) || fragments.Count != _journalCount || (layoutRan && delta is not { Aligned: true })))
        {
            return false;
        }

        FragmentTree tree = _tree;
        BoxTree boxes = _boxes;
        _tree = fragments;
        _boxes = fragments.Boxes;
        try
        {
            foreach (int entry in _culledClipped)
            {
                // A dead fragment was made again by a reshape, which paints what it makes with nothing left out.
                if (!fragments.IsDead(entry) && !ClippedAway(entry, asPainted: false, out _, out _, out _))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            _tree = tree;
            _boxes = boxes;
        }
    }

    // A position of the last paint, or one added up from the tree as it is now.
    private double TopOf(int f, bool asPainted)
    {
        if (asPainted)
        {
            return _absY[f];
        }

        double y = 0;
        for (; f >= 0; f = _tree.ParentOf(f))
        {
            y += _tree.BorderBoxOf(f).Y;
        }

        return y;
    }

    // The clip that hides the box, level by level outwards: what a clip lets through lies within its box, so a clip that is itself out of
    // sight of the next one hides the content with it. When that clip scrolls, k is its scroll entry, and m and ty the band it was tested at.
    private bool ClippedAway(int entry, bool asPainted, out int k, out double m, out float ty)
    {
        k = -1;
        m = 0;
        ty = 0;
        // A containing block is a tree ancestor, so with no clip up the tree there is none up the chain of them either.
        if (!_underClip[entry])
        {
            return false;
        }

        int target = entry, cb = ContainingBlockOf(entry);
        for (int steps = 0; cb > 0 && steps < MaxClipSteps; steps++, cb = ContainingBlockOf(cb))
        {
            if ((_flags[cb] & (FlagClips | FlagAtomic)) != (FlagClips | FlagAtomic))
            {
                continue;
            }

            // Only a scroll container clips both axes at its padding box; overflow: clip can clip one axis, or reach past the box.
            Box clip = _boxes.Make(_tree.BoxOf(cb));
            if (clip.Kind == BoxKind.Inline || !clip.Values.IsScrollContainer)
            {
                continue;
            }

            // How far the clip's content can move under it without a new layout.
            k = -1;
            ty = 0;
            if ((_flags[cb] & FlagScrollable) != 0)
            {
                k = _scrollEntryOf[cb];
                if (k < 0 || float.IsNaN(ty = asPainted ? _patch[k].LastY : _patch[k].CullTy))
                {
                    return false;
                }
            }

            Rect bb = _tree.BorderBoxOf(cb);
            Insets border = _tree.BorderOf(cb);
            double cbTop = TopOf(cb, asPainted);
            double top = cbTop + border.Top, bottom = cbTop + bb.Height - border.Bottom;
            m = Math.Max(bottom - top, MinCullMargin);
            double lo = top - ty - m, hi = bottom - ty + m;
            double y0 = TopOf(target, asPainted), y1 = y0 + _tree.BorderBoxOf(target).Height;
            if (target == entry)
            {
                Rect ov = _tree.OverflowOf(entry);
                y1 = y0 + Math.Max(y1 - y0, ov.Y + ov.Height);
                y0 += Math.Min(0, ov.Y);
            }

            if (bottom > top && double.IsFinite(m) && double.IsFinite(y0) && double.IsFinite(y1) && (y1 < lo || y0 > hi))
            {
                return StaysPut(entry, cb) && LeftOutAlone(entry) && (target != entry || InkStaysNear(entry));
            }

            // A scroll of this clip can bring the inner clip back into view, which only the margin of its own entry covers.
            if (k >= 0)
            {
                return false;
            }

            target = cb;
        }

        return false;
    }

    // Nothing inside a unit that does not clip it paints far from where layout put it: overflow says nothing about shadows and outlines.
    private bool InkStaysNear(int entry)
    {
        Box own = _boxes.Make(_tree.BoxOf(entry));
        if (own.Values.IsScrollContainer && own.Kind != BoxKind.Inline)
        {
            return true;
        }

        int f = _tree.FirstChildOf(entry), steps = 0;
        while (f >= 0)
        {
            if (++steps > MaxCulledSubtree)
            {
                return false;
            }

            if ((FragmentKind)_tree.KindOf(f) == FragmentKind.Box)
            {
                Box box = _boxes.Make(_tree.BoxOf(f));
                ref readonly ComputedValues v = ref box.Values;
                if (!ShadowsStayNear(v.BoxShadow) || !ShadowsStayNear(v.TextShadow) || v.HasOutline || SvgSpills(box))
                {
                    return false;
                }
            }

            int next = _tree.FirstChildOf(f);
            while (next < 0 && f != entry)
            {
                next = _tree.NextSiblingOf(f);
                f = _tree.ParentOf(f);
            }

            f = next;
        }

        return true;
    }

    // An inline SVG with visible overflow draws its shapes anywhere.
    private static bool SvgSpills(Box box) =>
        box.Kind == BoxKind.Replaced && box.Node.Replaced == ReplacedKind.Svg && (box.Values.OverflowX == OverflowKind.Visible || box.Values.OverflowY == OverflowKind.Visible);

    // Nothing between the box and the clip moves it from where layout put it, and nothing above it is a table, whose collapsed borders are
    // painted for the table as a whole.
    private bool StaysPut(int entry, int cb)
    {
        if (_tree.AnyScrollShift && _tree.ScrollShiftBoxOf(entry) >= 0)
        {
            return false;
        }

        bool within = true;
        for (int a = _tree.ParentOf(entry), steps = 0; a >= 0 && (within || _tree.HasTableBorders); a = _tree.ParentOf(a))
        {
            within &= a != cb;
            if (++steps > MaxClipSteps)
            {
                return false;
            }

            if ((FragmentKind)_tree.KindOf(a) == FragmentKind.Box)
            {
                Box above = _boxes.Make(_tree.BoxOf(a));
                ref readonly ComputedValues av = ref above.Values;
                if ((within && (av.CreatesEffectContext || av.Position is PositionKind.Sticky or PositionKind.Fixed
                        || (_tree.AnyScrollShift && _tree.ScrollShiftBoxOf(a) >= 0)))
                    || (_tree.HasTableBorders && above.Context is FormattingContext.Table))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The box paints nothing that reaches past itself and nothing the rest of the list depends on. A box made for no node (an anonymous
    // flex item, a part of a popup) is painted: nothing here says what it draws.
    private bool LeftOutAlone(int entry)
    {
        Box box = _boxes.Make(_tree.BoxOf(entry));
        ref readonly ComputedValues v = ref box.Values;
        return box.Kind is BoxKind.Container or BoxKind.Inline or BoxKind.Replaced && !box.Node.IsNull && box.Node.Replaced is ReplacedKind.None or ReplacedKind.Svg
            && v.Position is not (PositionKind.Sticky or PositionKind.Fixed) && !v.CreatesEffectContext && !v.IsMulticol && !SvgSpills(box)
            && ((_flags[entry] & FlagStackingContext) == 0 || _tree.FirstChildOf(entry) < 0)
            && ShadowsStayNear(v.BoxShadow) && ShadowsStayNear(v.TextShadow) && !v.HasOutline && !IsTopLayer(entry) && !MovedIntoFixed(entry)
            && box.Context is not (FormattingContext.Table or FormattingContext.TableCell) && (_tree.BoxOf(entry) != _editControlBox || _edit is null)
            && v.Control is ControlKind.None or ControlKind.Button or ControlKind.ButtonInput or ControlKind.Checkbox or ControlKind.Radio;
    }
}
