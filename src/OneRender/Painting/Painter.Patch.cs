using OneRender.Forms;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Painting;

// Rewriting part of the retained list in place.
//
// A full paint records, for every fragment, which items it wrote (a "span"). When a later layout changed few fragments and left every
// fragment where it was (same count, same kind, box and parent at every index), only those fragments and the boxes whose style or
// text was patched can paint differently. TryPatch paints just those again over their old slots. Anything that would not fit the old
// slots exactly (a different number of items, a new kind of scope) or that this path does not model returns false, and the caller
// paints the whole list.
public sealed partial class Painter
{
    // Per-fragment record of the last full paint.
    private int[] _spanStart = new int[64];
    private int[] _spanCount = new int[64];

    // Where the items of a box's outline stand (the outline is painted when its owner is left, not with the box).
    private int[] _olStart = new int[64];
    private int[] _olCount = new int[64];

    // Where the scroll bars of a scroll container stand: they are painted when the container is left, outside the span of any fragment.
    private int[] _barStart = new int[64];
    private int[] _barCount = new int[64];
    private byte[] _jflags = new byte[64];

    // Where the fragment sits in its paint owner's order: the phase list it is linked into and, for z-ordered entries, its z-index.
    private long[] _phaseOf = new long[64];

    // Set at the full paint: the fragment's scopes or neighbours make a rewrite unsafe.
    private const byte JUnpatchable = 1;

    // The box carries something whose paint depends on other boxes: text decoration on descendants' text, outlines painted by an owner.
    private const byte JDecoration = 2;
    private const byte JOutline = 4;

    // The box paints from data this path does not follow: columns, tables, sticky offsets, effects.
    private const byte JSpecial = 8;

    // Some fragment below this one was painted inside clips of containing blocks that lie above it in the tree (a stacking-context child
    // reached through this one). Those clips come from this fragment's geometry, so a change here may change what it painted.
    private const byte JBelow = 16;

    // Set with JUnpatchable on a scroll container whose only scopes are its clip, its scroll transform and its bars: its items can be moved with the box.
    private const byte JScroller = 32;

    // Painting the box reported that the host did not supply one image. A patch that paints it again must hear the same, once.
    private const byte JReported = 128;

    // Something in this fragment's subtree is painted from other fragments of it (the ellipsis of a line, column and gap rules, collapsed borders and
    // backgrounds under table cells, a select or a range from their parts): a change anywhere inside paints the page again, as does moving such
    // a box; one outside does not.
    private const byte JWhole = 64;

    // The list holds such fragments, so the changes are checked against them. A sticky box moves with layout around it, so its measures are taken again after one.
    private bool _hasWhole;
    private bool _hasSticky;
    private bool _prepassWhole;
    private bool _prepassSticky;
    private int[] _wholeSeen = new int[64];

    // Whether the tree of the record had gap rules: a layout may move, drop or bring back their lines without changing any fragment.
    private bool _journalGaps;

    private int[] _rMark = new int[64];
    private int[] _rDone = new int[64];
    private int[] _rList = new int[64];
    private int[] _chain = new int[64];
    private int[] _tbMark = new int[64];
    private int _rStamp;
    private int _rCount;

    private RectF _canvasRect;
    private int _canvasStart;
    private int _canvasCount;
    private bool _canvasInRoot;
    private bool _noPatch;

    // A paint of the whole page is running, and not a patch of the list.
    private bool _fullPaint;
    private bool _journalPending;
    private bool _journalValid;
    private bool _journalRecoverable;

    // How many of the diagnostics of the last full paint are tied to the boxes or the canvas that raised them, and whether the canvas raised one. A list
    // whose diagnostics are not all tied, or that met a limit, is not patched: a patch could not tell which of them still hold.
    private int _attributed;
    private bool _canvasReported;

    // Whether the tree of the record had collapsed table borders, each table's painted as one stretch whose place is kept where an outline's would be.
    private bool _journalBorders;

    // The tables whose borders the patch under way paints again.
    private int[] _borderTables = new int[4];
    private int _borderTableCount;

    // Where the stretch being replaced ended, while the records are moved for a splice of a table's borders; -1 otherwise.
    private int _splicedStretchEnd = -1;

    // How many diagnostics there were when the patch or repaint under way began.
    private int _patchSaid;
    private FragmentTree? _journalTree;
    private RetainedDisplayList? _journalRetained;
    private int _journalVersion;
    private int _journalCount;
    private int _journalItems;
    private long _journalPayload;
    private PaintOptions _journalOptions;

    /// <summary>Why the last <see cref="TryPatch"/> declined before it began (bits), or 100 + a step of the patch itself (a diagnostic for tests).</summary>
    internal int LastPatchDecline { get; private set; }

    /// <summary>How many flushes rewrote the list in place (a diagnostic for tests and benchmarks).</summary>
    internal int PatchedPaints { get; private set; }

    /// <summary>The fragment count the retained list was last painted or patched for (a diagnostic for tests).</summary>
    internal int JournalCount => _journalCount;

    /// <summary>The layout version the retained list was last painted or patched for.</summary>
    internal int JournalVersion => _journalVersion;

    // With <paramref name="ownScopes"/> the box's transform, opacity and other effects are left out: painting its own items again writes those scopes,
    // and the rewrite fails when they do not come out as they stand.
    private byte JournalFlagsOf(Box b, in ComputedValues v, bool ownScopes = false)
    {
        byte f = 0;
        if (v.TextDecorationLine != TextDecorationLines.None)
        {
            f |= JDecoration;
        }

        if (v.HasOutline)
        {
            f |= JOutline;
        }

        // A text area's frame and resize handle are written on entering it, like any box's decoration, so painting it again as a unit brings them up to date.
        if (v.Control != Forms.ControlKind.None && !(ownScopes && v.Control == Forms.ControlKind.TextArea))
        {
            if (v.Control is Forms.ControlKind.TextField or Forms.ControlKind.Password or Forms.ControlKind.TextArea or Forms.ControlKind.Button or Forms.ControlKind.ButtonInput
                or Forms.ControlKind.Checkbox or Forms.ControlKind.Radio or Forms.ControlKind.Progress or Forms.ControlKind.Meter)
            {
                // These paint from their own state: a change to the box itself paints the page again, while the text inside one (what is typed
                // into a textarea) is rewritten in place like any other text.
                f |= JSpecial;
            }
            else
            {
                // The others paint from other boxes too. A fieldset's border reads its legend only, so what else it holds is patched as usual.
                _hasWhole = true;
                f |= v.Control == Forms.ControlKind.Fieldset ? JSpecial : JWhole;
            }
        }

        // A table whose rows paint only themselves (no column, no row group with a background laid under its cells) is patched like any block. Its collapsed
        // borders are painted together after its blocks, and are painted again with whatever changes in it; an outline on such a table is painted with the page.
        bool tableWhole = b.Context == FormattingContext.Table && (!TablePaintsRowsAlone(b) || (v.BorderCollapse == BorderCollapseKind.Collapse && v.HasOutline));
        if (v.IsMulticol || tableWhole || v.Position == PositionKind.Sticky || (!ownScopes && v.CreatesEffectContext))
        {
            f |= JSpecial;
        }

        _hasSticky |= v.Position == PositionKind.Sticky;

        // text-overflow is decided per line while painting. It cuts no line of a flex or grid container, whose text stands in items of their own.
        bool cutsLines = v.TextOverflow != TextOverflowKind.Clip && v.OverflowX != OverflowKind.Visible && b.Context is not (FormattingContext.Flex or FormattingContext.Grid);
        if (v.IsMulticol || tableWhole || cutsLines)
        {
            _hasWhole = true;
            f |= JWhole;
        }

        return f;
    }

    // CSS2 §17.5.1: the background of a column, column group or row group shows under their cells, so it is painted from the cells and a row added or dropped
    // changes it; a row's is painted from its own cells and goes with the row.
    private static bool TablePaintsRowsAlone(Box table)
    {
        for (Box c = table.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Context is FormattingContext.TableColumn or FormattingContext.TableColumnGroup)
            {
                return false;
            }

            if (c.Context is FormattingContext.TableRowGroup or FormattingContext.TableHeaderGroup or FormattingContext.TableFooterGroup)
            {
                ref readonly ComputedValues gv = ref c.Values;
                if (gv.BackgroundColor.A != 0 || gv.Background.HasImages)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private void RecordEnter(int top, int start, int entriesBefore)
    {
        ref Frame fr = ref _stack[top];
        int f = fr.Fragment;
        _spanStart[f] = start;
        _spanCount[f] = _list.Count - start;
        if (fr.PreClips > 0 || _patchCount != entriesBefore || fr.Group || fr.Host || fr.ClipProp || fr.ClampClip || fr.Outer || fr.Scroll || fr.Bars || fr.FxOuter != 0 || fr.FxInner != 0)
        {
            _jflags[f] |= JUnpatchable;
            if (fr.PreClips == 0 && !fr.Group && !fr.Host && !fr.ClipProp && !fr.ClampClip && !fr.Outer && fr.FxOuter == 0 && fr.FxInner == 0 && fr.Clip
                && _patchCount - entriesBefore == (fr.Scroll ? 1 : 0))
            {
                _jflags[f] |= JScroller;
            }
        }

        if (fr.PreClips > 0)
        {
            _preClipped[f] = 1;
            for (int a = _tree.ParentOf(f); a >= 0 && (_jflags[a] & JBelow) == 0; a = _tree.ParentOf(a))
            {
                _jflags[a] |= JBelow;
            }
        }
    }

    private bool _journalSpelling;
    private SpellingView.Entry[]? _journalSpell;
    private int _journalEditBox = -1;
    private int _journalEditSource = -1;

    // The text control being edited when the list was painted in the fixed shape that lets a caret or selection be rewritten in place (see
    // Painter.Caret), with the first and last fragment of its text, which hold the selection and caret items. Null when there was none.
    private TextEditView? _journalEditView;
    private EditSignature _journalEditSig;
    private int _journalSelFragment = -1;
    private int _journalCaretFragment = -1;

    // An empty control: its caret is an item of the control's own box, which a patch leaves alone as long as nothing about the control changed.
    private bool _journalEditEmpty;
    private bool _journalEditVisible;
    private int _journalEditOffset;
    private int _journalEditLength;

    private void RecordJournal(FragmentTree fragments, RetainedDisplayList retained, in PaintOptions options)
    {
        _journalValid = true;
        _journalRecoverable = false;
        _journalTree = fragments;
        _journalRetained = retained;
        _journalVersion = fragments.Version;
        _journalCount = fragments.Count;
        _journalItems = retained.Current.Count;
        _journalGaps = fragments.HasGapRules;
        _journalBorders = fragments.HasTableBorders;
        // Only a full paint sets this: patches that replace a range leave the old payload behind, and the limit on it is what ends that.
        _journalPayload = retained.Current.PayloadSize;
        _journalOptions = options;
        _journalSpelling = options.Spelling is not null;
        _journalSpell = options.Spelling is { Count: > 0 } sv ? [.. sv.Entries] : null;
        _journalEditBox = _editControlBox;
        _journalEditSource = options.Editing?.SourceElement ?? -1;
        RecordJournalEdit(in options);

        retained.Current.ReserveHeadroom();
        SnapshotHostEditing();
    }

    // The control being edited, as the record of the last paint keeps it. A single-line field is patched too, when its text is one fragment:
    // that fragment's span holds the field's clip and shift items, so rewriting it follows the scroll that typing causes.
    private void RecordJournalEdit(in PaintOptions options)
    {
        _journalEditView = _caretFixed && options.Editing is { } view && (_caretEmpty || view.Multiline || _slotFragment == _caretFrag) ? view : null;
        _journalEditEmpty = _journalEditView is not null && _caretEmpty;
        if (_journalEditView is null)
        {
            return;
        }

        _journalEditSig = PatchSignature(_journalEditView);
        _journalEditVisible = _journalEditView.CaretVisible;
        _journalEditOffset = _journalEditView.CaretOffset;
        _journalEditLength = _editTextNode.Text.Length;
        _journalSelFragment = _journalEditEmpty ? -1 : _slotFragment;
        _journalCaretFragment = _journalEditEmpty ? -1 : _caretFrag;
    }

    // Whether any fragment to be painted again belongs to the control being edited.
    private bool MarkedInsideEditControl()
    {
        for (int k = 0; k < _rCount; k++)
        {
            for (int b = _tree.BoxOf(_rList[k]); b >= 0; b = _boxes.ParentOf(b))
            {
                if (b == _journalEditBox)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool SameOptions(in PaintOptions o) =>
        o.ViewportWidth == _journalOptions.ViewportWidth && o.ViewportHeight == _journalOptions.ViewportHeight
        && ReferenceEquals(o.Scroll, _journalOptions.Scroll) && ReferenceEquals(o.Images, _journalOptions.Images)
        && ReferenceEquals(o.Fonts, _journalOptions.Fonts) && o.DevicePixelRatio == _journalOptions.DevicePixelRatio && o.FormTheme == _journalOptions.FormTheme
        && !o.Tags && SameEditing(o.Editing) && SameHostView(o.HostEditing) && o.Spelling is null && !_journalSpelling && _scrolledFields.Count == 0 && o.Form?.HasScrolledFields != true && string.Equals(o.BaseUrl, _journalOptions.BaseUrl, StringComparison.Ordinal);

    // The editing view may come and go while only the selected range is on it: the painter keeps what the last paint drew, so a patch can start from it.
    // A caret, an IME preedit or an editing host's highlight on either side needs the page painted again.
    private bool SameHostView(HostEditView? now)
    {
        HostEditView? was = _journalOptions.HostEditing;
        if ((now is null) == (was is null))
        {
            return true;
        }

        bool nowOk = now is null || (now.HasSelectionRange && now.SegmentCount == 0 && now.CaretTextSource < 0 && now.CaretElementSource < 0 && now.CompositionTextSource < 0);
        bool wasOk = was is null || (_jsRange && _jhCaretFragment < 0 && _jhSegCount == 0 && _jhEmptyBox < 0 && _jhCompBox < 0);
        return nowOk && wasOk;
    }

    // Either nothing is edited, or the same control is edited with the same view and what it shows (text, caret, selection) may have changed.
    private bool SameEditing(TextEditView? now) =>
        now is null ? _journalOptions.Editing is null : _journalEditView is not null && ReferenceEquals(now, _journalEditView) && PatchSignature(now).Equals(_journalEditSig)
            && (!_journalEditEmpty || now.CaretOffset == _journalEditOffset);

    // What must be equal for a rewrite of the edited text to be enough. The scroll of a single-line field is not part of it: the rewrite
    // writes the field's clip and shift items again from the view. Nor is the number of the element in the styled tree, which edits
    // elsewhere can change; that it is the same control is checked by its box.
    private static EditSignature PatchSignature(TextEditView e) => EditSignature.Of(e) with { ScrollX = 0, Source = 0 };

    /// <summary>
    /// Brings the retained list up to date by painting again only the fragments that can look different, over the items they wrote
    /// last time. The damage of every changed item is added to <see cref="RetainedDisplayList.Damage"/>.
    /// </summary>
    /// <param name="fragments">The laid-out tree.</param>
    /// <param name="retained">The list the last paint through this painter produced.</param>
    /// <param name="options">The options of the last paint.</param>
    /// <param name="delta">What layout changed; ignored unless <paramref name="layoutRan"/>.</param>
    /// <param name="layoutRan">True when a layout ran since the last paint.</param>
    /// <param name="layouts">How many layouts <paramref name="delta"/> adds up.</param>
    /// <returns>False when the list was left as it was or partly rewritten and the caller must paint it in full (the damage so far stays valid).</returns>
    internal bool TryPatch(FragmentTree fragments, RetainedDisplayList retained, in PaintOptions options, LayoutDelta? delta, bool layoutRan, int layouts = 1)
    {
        LastPatchDecline = 0;
        if (_scrollingPerspective)
        {
            // A scroll moves matrices under such a scroller, which no option or layout shows.
            return Fail();
        }

        if (_has3D)
        {
            // Planes of a 3D rendering context depend on all their ancestors and on each other's depth.
            return false;
        }

        // Fragments added and removed, with the two trees paired by the layout, are followed too (Painter.Structural.cs).
        bool mapped = layoutRan && delta is { Mapped: true, Aligned: false } && StructuralPatchEnabled && !_journalEditEmpty && delta.OldCount == _journalCount && delta.NewCount == fragments.Count;
        if (!_journalValid || !ReferenceEquals(_journalTree, fragments) || !ReferenceEquals(_journalRetained, retained) || Observer is not null
            || !SameOptions(in options) || (!mapped && fragments.Count != _journalCount) || fragments.Version != _journalVersion + (layoutRan ? layouts : 0)
            || (layoutRan && !mapped && (delta is null || !delta.Aligned))
            || (layoutRan && (_journalGaps || fragments.HasGapRules)))
        {
            LastPatchDecline = (_journalValid ? 0 : 1) + (ReferenceEquals(_journalTree, fragments) ? 0 : 2) + (SameOptions(in options) ? 0 : 4) + (!mapped && fragments.Count != _journalCount ? 8 : 0)
                + (fragments.Version != _journalVersion + (layoutRan ? layouts : 0) ? 16 : 0) + (layoutRan && !mapped && (delta is null || !delta.Aligned) ? 32 : 0)
                + (layoutRan && (_journalGaps || fragments.HasGapRules) ? 64 : 0);
            return false;
        }

        // With the two trees paired, the check waits until the records stand at the new numbers (Patch).
        if (!mapped && !CulledStayAway(fragments, delta, layoutRan))
        {
            return Fail();
        }

        BoxTree boxes = fragments.Boxes;
        DisplayList list = retained.Current;
        if (boxes.TouchedExotic)
        {
            return Fail();
        }

        if ((boxes.TouchedOverflow && !boxes.TouchedOverflowOnlyByRegeneration) || list.Count != _journalItems || list.PayloadSize > (2 * _journalPayload) + 4096 || list.Rewriting)
        {
            return Fail();
        }

        _shiftBroken = false;
        _tree = fragments;
        _undecoratedStamp++;
        _boxes = boxes;
        using VisitedPaintScope visited = boxes.BeginVisitedPaint();
        _list = list;
        _list.RemapClashes = true;
        try
        {
            bool ok = Patch(retained, delta, layoutRan, in options, mapped);
            if (ok && (list.Clashes != 0 || _has3D))
            {
                ok = Fail();
            }
            else if (!ok && LastPatchDecline == 0)
            {
                Fail();
            }

            if (!ok)
            {
                // Items were rewritten in their own slots, so the list is as sound as before; only the record of what each fragment painted can no longer be
                // trusted for the next patch. Repainting the control that changed (TryRepaintUnit) can still use it.
                _journalValid = false;
                _journalRecoverable = !_shiftBroken;
                return false;
            }

            if (layoutRan && delta!.ShiftCount > 0)
            {
                ShiftedPaints++;
            }

            _journalVersion = fragments.Version;
            _journalCount = fragments.Count;
            if (mapped)
            {
                MappedPaints++;
            }

            if (_journalEditView is not null && mapped)
            {
                // Items before the control's may have come or gone: the caret's record is made again from what was just painted.
                RecordCaret(fragments, retained, in options);
            }
            else if (_journalEditView is not null && !_journalEditEmpty)
            {
                // The items are where they were, so the caret's record stands, now for this tree version.
                _caretVersion = fragments.Version;
                _caretSignature = EditSignature.Of(_journalEditView);
                _recolorSlots = _edRecolorSlots;
                _recolorTemplate = _edRecolorTemplate;
            }
            else if (_journalEditEmpty)
            {
                _caretVersion = fragments.Version;
                // A blink that falls in the same step rewrites the caret, which the patch above did not paint.
                if (_journalEditView!.CaretVisible != _journalEditVisible)
                {
                    if (!PatchCaret(retained, _journalEditView, in options))
                    {
                        return Fail();
                    }

                    _journalEditVisible = _journalEditView.CaretVisible;
                }
            }

            PatchedPaints++;
            if (Diagnostics.Dropped > 0)
            {
                _journalValid = false;
            }

            return RepaintFrames(fragments, retained) || Fail();
        }
        finally
        {
            _tree = null!;
            _boxes = null!;
            list.RemapClashes = false;
            _list = null!;
        }
    }

    internal string DebugSpan(int f) => f < 0 || f >= _n ? "-" : $"start {_spanStart[f]} count {_spanCount[f]} jflags {_jflags[f]} flags {_flags[f]} skipBg {_skipBackground} rootBg {_rootPaintsBackground} canvasInRoot {_canvasInRoot}";

    /// <summary>The fragment the last patch could not classify again (a diagnostic for tests).</summary>
    internal int LastReclassifyFragment { get; private set; } = -1;

    // For <see cref="LastPatchDecline"/>: the patch stood, but the animated items over it could not be written. Always false.
    internal bool DeclineAnimated() => Fail();

    private bool Fail([System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        LastPatchDecline = 100000 + line;
        return false;
    }

    // The viewport's overflow source and scroll range follow the document's extent after a layout; false when what they decide (which items exist) changed.
    private bool PatchViewportState(RetainedDisplayList retained)
    {
        ViewportOverflow.Resolve(_boxes, out _, out _, out int source);
        if (source != _vpSource || _boxes.ViewportBars != _paintedViewportBars)
        {
            return false;
        }

        if (_scroll is null && _boxes.ViewportBars == 0)
        {
            return true;
        }

        // The viewport scroll range follows the document's extent. The entries that clamp against it take the new range;
        // whether the document scrolls at all decides which items exist, so that cannot change.
        ScrollRange range = ScrollState.GetViewportRange(_tree, _vw, _vh);
        if (_scroll is not null && !range.Equals(_vpRange))
        {
            if (range.CanScroll != _vpRange.CanScroll)
            {
                return false;
            }

            _vpRange = range;
            for (int k = 0; k < _patchCount; k++)
            {
                if (_patch[k].Kind is PatchViewportKind or PatchFixedKind)
                {
                    _patch[k].Range = range;
                }
            }
        }

        // The viewport's own bars are sized by the range and are painted last, outside any fragment's span.
        return _boxes.ViewportBars == 0 || range.Equals(_vbRange) || RewriteViewportBars(retained.Damage);
    }

    private bool Patch(RetainedDisplayList retained, LayoutDelta? delta, bool layoutRan, in PaintOptions options, bool mapped)
    {
        _images = _journalOptions.Images;
        _form = _journalOptions.Form;
        _fonts = _journalOptions.Fonts;
        _formTheme = _journalOptions.FormTheme;
        _dpr = _journalOptions.DevicePixelRatio > 0 && double.IsFinite(_journalOptions.DevicePixelRatio) ? _journalOptions.DevicePixelRatio : 1;
        _scroll = _journalOptions.Scroll;
        _vw = _journalOptions.ViewportWidth;
        _vh = _journalOptions.ViewportHeight;
        _scopes = 0;
        _elLine = -1;
        if (layoutRan && !PatchViewportState(retained))
        {
            return Fail();
        }

        // Borders where there were none have no stretch in the list to be written over.
        if (layoutRan && !_journalBorders && _tree.HasTableBorders)
        {
            return Fail();
        }

        _ordBoxCount = 0;
        BeginUnits();
        _patchSaid = Diagnostics.Items.Count;
        int reporters = mapped ? CountReporters() : 0;
        if (mapped && !MapFragments(delta!, in options))
        {
            // The records may be partly at their new places: nothing else may build on them.
            _shiftBroken = true;
            return false;
        }

        if (mapped && !CulledStayAway(_tree, delta, layoutRan, paired: true))
        {
            return Fail();
        }

        if (layoutRan && delta!.ShiftCount > 0 && !ShiftItems(delta, retained.Damage))
        {
            _shiftBroken = true;
            LastPatchDecline = 100000;
            return Fail();
        }

        if (mapped && !MapItems(delta!, retained))
        {
            _shiftBroken = true;
            return false;
        }

        // The fragments that can paint differently.
        if (++_rStamp == int.MaxValue)
        {
            Array.Clear(_rMark);
            Array.Clear(_rDone);
            Array.Clear(_tbMark);
            Array.Clear(_wholeSeen);
            _rStamp = 1;
        }

        _rCount = 0;
        if (_journalEditEmpty && _journalEditView is not null)
        {
            ResolveEditing(in options);
            if (_edit is null || _editControlBox != _journalEditBox || _editTextNode.Text.Length != _journalEditLength)
            {
                return Fail();
            }
        }
        else if (_journalEditView is not null)
        {
            // The selection items sit in the first fragment of the text and the caret in the last: both are written again from the view.
            ResolveEditing(in options);
            if (_edit is null || _editControlBox != _journalEditBox || _journalSelFragment >= _n || _journalCaretFragment >= _n)
            {
                return Fail();
            }

            Mark(_journalSelFragment);
            Mark(_journalCaretFragment);

            // Typing keeps the caret in view by scrolling the control, in the same step as the edit.
            int scrolled = PatchScrollCore(_list, retained.Damage);
            if (scrolled == CullExceeded)
            {
                // The scroll moved further than the margin the list was painted with: the content now in view was left out.
                return Fail();
            }

            if (scrolled > 0)
            {
                _list.ImagesRewritten = true;
            }
        }

        int limit = _n / 2;
        bool canvasMoved = false;
        if (layoutRan)
        {
            for (int k = 0; k < delta!.Count; k++)
            {
                int i = delta.IndexAt(k);
                byte dflags = delta.FlagsAt(k);
                if (InUnit(i))
                {
                    continue;
                }

                if (i == 0 && !_canvasRect.Equals(CanvasRect(_vw, _vh)))
                {
                    // The canvas background spans the root's border box and overflow and is painted outside any fragment's span.
                    canvasMoved = true;
                }

                if (i == 0 && !_canvasInRoot && _canvasCount > 0)
                {
                    // An image on the canvas is placed by the root's box, which can change while the canvas keeps its size.
                    canvasMoved = true;
                }

                if ((i == 0 || i == _skipBackground) && PaintsNothingOfItsOwn(i) && (dflags & LayoutDelta.Moved) == 0 && (delta.ShiftCount > 0 || (dflags & LayoutDelta.BoxChanged) == 0))
                {
                    // The root and the body whose background went to the canvas paint nothing of their own; the canvas follows the root's size above.
                    continue;
                }

                if ((dflags & LayoutDelta.BoxChanged) != 0 && ((_flags[i] & (FlagScroller | FlagSticky | FlagAnchor)) != 0 || ((_flags[i] & FlagAtomic) != 0 && !IsUnscopedLeaf(i)) || (_jflags[i] & (JUnpatchable | JSpecial | JBelow | JDecoration | JOutline)) != 0))
                {
                    // What the last paint recorded about the box (scroll entries, effects) belongs to the box that was replaced.
                    if (!RepaintContextOf(i))
                    {
                        return Fail();
                    }

                    continue;
                }

                if (dflags == LayoutDelta.OverflowOnly)
                {
                    // Only boxes that clip or scroll read their overflow (whether they can scroll decides their scope).
                    if ((_flags[i] & FlagScroller) != 0)
                    {
                        Mark(i);
                    }

                    continue;
                }

                Mark(i);
                if ((dflags & LayoutDelta.Moved) != 0)
                {
                    MarkSubtree(i);
                }

                if ((dflags & LayoutDelta.BoxChanged) != 0)
                {
                    NoteBoxChanged(i);
                }

                if (_rCount > limit)
                {
                    return Fail();
                }
            }

            if (_ordBoxCount > 0 && !RenumberPieces(limit))
            {
                return Fail();
            }
        }

        if (canvasMoved && _canvasInRoot)
        {
            return Fail(); // the canvas is painted inside the root's effect scopes: paint everything again
        }

        if (canvasMoved)
        {
            if (_canvasCount == 0)
            {
                // No canvas item exists; only the remembered extent moves.
                _canvasRect = CanvasRect(_vw, _vh);
            }
            else
            {
                // The canvas is painted again over its slots with the new extent: the same items, and no scroll or effect records of its own.
                _list.BeginRewrite(_canvasStart, _canvasCount, retained.Damage);
                int said = Diagnostics.Items.Count, entries = _patchCount;
                PaintCanvas(_journalOptions);
                if (!_list.EndRewrite() || !CanvasSaidTheSame(said) || _patchCount != entries)
                {
                    return Fail();
                }
            }
        }

        BoxTree boxes = _boxes;
        bool textTouched = false;
        ResolveHostEditing(in options);
        if (_hostEdit is not null || _jsRange || _jhCaretFragment >= 0 || _jhSegCount > 0 || _jhEmptyBox >= 0 || _jhCompBox >= 0)
        {
            if (!MarkHostEditing(ref textTouched))
            {
                return Fail();
            }
        }

        for (int t = 0; t < boxes.TouchedCount; t++)
        {
            int tb = boxes.TouchedAt(t);
            if (boxes.KindOf(tb) == (byte)BoxKind.Text)
            {
                if (_journalEditView is not null && !_journalEditEmpty && boxes.TouchedByTextAt(t))
                {
                    // What typing into the edited control changed in its text is in the layout delta: the fragments laid out again.
                    continue;
                }

                // Text fragments are not chained by box; they are found by one scan below.
                if (_tbMark.Length < boxes.Count)
                {
                    _tbMark = new int[Math.Max(boxes.Count, _tbMark.Length * 2)];
                }

                _tbMark[tb] = _rStamp;
                textTouched = true;
                continue;
            }

            for (int f = _tree.FirstFragmentOfBox(tb); f >= 0; f = _tree.NextOfBoxOf(f))
            {
                Mark(f);
            }

            if (_rCount > limit)
            {
                return Fail();
            }
        }

        if (textTouched)
        {
            for (int f = 0; f < _n; f++)
            {
                if ((FragmentKind)_tree.KindOf(f) == FragmentKind.Text && _tbMark[_tree.BoxOf(f)] == _rStamp)
                {
                    Mark(f);
                }
            }

            if (_rCount > limit)
            {
                return Fail();
            }
        }

        if (_hasWhole && !ChangesStayOutsideWholes(layoutRan ? delta : null))
        {
            return Fail();
        }

        // Geometry and classification again, parents before children.
        for (int k = 0; k < _rCount; k++)
        {
            int c = _rList[k];
            int sp = 0;
            while (c >= 0 && _rMark[c] == _rStamp && _rDone[c] != _rStamp)
            {
                _chain[sp++] = c;
                c = _tree.ParentOf(c);
            }

            while (sp > 0)
            {
                int x = _chain[--sp];
                _rDone[x] = _rStamp;
                if (InUnit(x))
                {
                    continue;
                }

                int said = Diagnostics.Items.Count;
                byte flags = _flags[x];
                long phase = _phaseOf[x];
                if (!Reclassify(x) || Diagnostics.Items.Count != said)
                {
                    _flags[x] = flags;
                    _phaseOf[x] = phase;
                    if (Diagnostics.Items.Count != said || !RepaintContextOf(x))
                    {
                        LastReclassifyFragment = x;
                        return Fail();
                    }
                }
            }
        }

        if (_journalEditEmpty && _journalEditView is not null && MarkedInsideEditControl())
        {
            return Fail();
        }

        // Paint them again over their old slots.
        DamageRegion damage = retained.Damage;
        _snapActive = false;
        if (_unitCount == 0)
        {
            SnapshotRows(retained);
        }

        for (int k = 0; k < _rCount; k++)
        {
            if (!InUnit(_rList[k]) && !Rewrite(_rList[k], damage) && !RepaintContextOf(_rList[k]))
            {
                LastReclassifyFragment = _rList[k];
                _snapActive = false;
                return Fail();
            }
        }

        if (!RewriteTableBorders(layoutRan ? delta : null, damage))
        {
            _snapActive = false;
            return Fail();
        }

        if (_unitCount == 0)
        {
            DetectRowMove(retained);
        }
        else if (!PaintUnits(damage))
        {
            // Stretches may have moved under the records.
            _shiftBroken = true;
            return false;
        }

        bool stickies = layoutRan && _hasSticky;
        if (stickies && !RemeasureStickies())
        {
            return Fail();
        }

        // A full paint reads the scroll offsets as they stand: a host that scrolled a box and asked for a repaint without PatchScroll gets the same.
        if (_journalEditView is null || _journalEditEmpty || stickies)
        {
            int scrolled = PatchScrollCore(_list, damage);
            if (scrolled == CullExceeded)
            {
                return Fail();
            }

            if (scrolled > 0)
            {
                _list.ImagesRewritten = true;
            }
        }

        // A box that reported something and is gone, or was made again, leaves a report a full paint would not make.
        if (mapped && CountReporters() != reporters)
        {
            return Fail();
        }

        SnapshotHostEditing();
        _journalOptions = _journalOptions with { HostEditing = options.HostEditing };
        return true;
    }

    // The root's items are the viewport's scroll transform and the body's (when its background went to the canvas) none: neither reads the box's size.
    // The viewport is no box's clip, so content painted inside clips from further up says nothing about the root's own transform.
    private bool PaintsNothingOfItsOwn(int i) =>
        _spanCount[i] == 0 || (i == 0 && _spanCount[i] == 1 && _spanStart[i] >= 0 && _list[_spanStart[i]].Kind == ItemKind.PushTransform && (_jflags[i] & ~(JUnpatchable | JBelow)) == 0 && (_flags[i] & FlagClips) == 0);

    // The ids of a box's fragments carry the number of the fragment among those of its box, in tree order. A fragment that came to stand for another box (a node
    // was replaced or moved) changes the numbers of the fragments its new box already had, which stay where they were in an aligned layout.
    private int[] _ordBoxes = new int[8];
    private int _ordBoxCount;

    private void NoteBoxChanged(int i)
    {
        FragmentKind kind = (FragmentKind)_tree.KindOf(i);
        int box = _tree.BoxOf(i);
        if (box < 0 || kind is not (FragmentKind.Box or FragmentKind.Text))
        {
            return;
        }

        NoteOrdinalBox(box);
    }

    private void NoteOrdinalBox(int box)
    {
        if (_ordBoxCount == _ordBoxes.Length)
        {
            Array.Resize(ref _ordBoxes, _ordBoxCount * 2);
        }

        _ordBoxes[_ordBoxCount++] = box;
    }

    // Numbers the fragments of the boxes noted above in tree order, as a full paint does, and marks the ones whose number changed to be painted again.
    private bool RenumberPieces(int limit)
    {
        int boxCount = _boxes.Count;
        if (_boxOrdinal.Length < boxCount)
        {
            Array.Resize(ref _boxOrdinal, Math.Max(boxCount, _boxOrdinal.Length * 2));
        }

        // _boxOrdinal counts the noted boxes; -1 marks the ones that are not.
        for (int k = 0; k < _ordBoxCount; k++)
        {
            _boxOrdinal[_ordBoxes[k]] = 0;
        }

        int[] noted = _ordBoxes;
        int notedCount = _ordBoxCount;
        _ordBoxCount = 0;
        if (_ordMark.Length < boxCount)
        {
            _ordMark = new int[Math.Max(boxCount, _ordMark.Length * 2)];
        }

        _ordStamp++;
        for (int k = 0; k < notedCount; k++)
        {
            _ordMark[noted[k]] = _ordStamp;
        }

        int f = 0;
        while (f >= 0)
        {
            FragmentKind kind = (FragmentKind)_tree.KindOf(f);
            int box = _tree.BoxOf(f);
            if (box >= 0 && kind is FragmentKind.Box or FragmentKind.Text && _ordMark[box] == _ordStamp)
            {
                int expected = _boxOrdinal[box]++;
                if (_ordinal[f] != expected)
                {
                    _ordinal[f] = expected;
                    Mark(f);
                    if (_rCount > limit)
                    {
                        return false;
                    }
                }
            }

            int c = _tree.FirstChildOf(f);
            if (c >= 0)
            {
                f = c;
                continue;
            }

            while (f >= 0)
            {
                int next = _tree.NextSiblingOf(f);
                if (next >= 0)
                {
                    f = next;
                    break;
                }

                f = _tree.ParentOf(f);
            }
        }

        return true;
    }

    private int[] _ordMark = new int[64];
    private int _ordStamp;

    private void Mark(int i)
    {
        if (_rMark[i] == _rStamp)
        {
            return;
        }

        _rMark[i] = _rStamp;
        _rList[_rCount++] = i;
    }

    private void MarkSubtree(int root)
    {
        int c = _tree.FirstChildOf(root);
        while (c >= 0)
        {
            Mark(c);
            int f = _tree.FirstChildOf(c);
            if (f >= 0)
            {
                c = f;
                continue;
            }

            while (true)
            {
                int next = _tree.NextSiblingOf(c);
                if (next >= 0)
                {
                    c = next;
                    break;
                }

                c = _tree.ParentOf(c);
                if (c == root || c < 0)
                {
                    c = -1;
                    break;
                }
            }
        }
    }

    // True when nothing that changed is, or lies inside, a fragment marked JWhole. Fragments are looked at once each, however many changes share a parent.
    private bool ChangesStayOutsideWholes(LayoutDelta? delta)
    {
        if (_wholeSeen.Length < _n)
        {
            _wholeSeen = new int[Math.Max(_n, _wholeSeen.Length * 2)];
        }

        for (int k = 0; k < _rCount; k++)
        {
            if (!OutsideWholes(_rList[k]))
            {
                return false;
            }
        }

        for (int k = 0; delta is not null && k < delta.Count; k++)
        {
            if (!OutsideWholes(delta.IndexAt(k)))
            {
                return false;
            }
        }

        // A box that changed may have no fragment of its own (an option of a select): the boxes that hold it are asked.
        for (int t = 0; t < _boxes.TouchedCount; t++)
        {
            for (int b = _boxes.TouchedAt(t), guard = 0; b >= 0 && guard < 4096; b = _boxes.ParentOf(b), guard++)
            {
                int f = _tree.FirstFragmentOfBox(b);
                if (f >= 0)
                {
                    if (!OutsideWholes(f))
                    {
                        return false;
                    }

                    break;
                }
            }
        }

        return true;
    }

    private bool OutsideWholes(int f)
    {
        // A context painted as a whole takes what it holds with it.
        if (InUnit(f))
        {
            return true;
        }

        // A stamp is left on the way up only when the whole walk ends well: the first walk that does not ends the patch.
        for (int a = f; a >= 0 && _wholeSeen[a] != _rStamp; a = _tree.ParentOf(a))
        {
            if ((_jflags[a] & JWhole) != 0)
            {
                return false;
            }

            _wholeSeen[a] = _rStamp;
        }

        return true;
    }

    private bool Reclassify(int x)
    {
        if (((x == 0 && !_rootPaintsBackground) || x == _skipBackground) && WasTouched(_tree.BoxOf(x)))
        {
            // The canvas background belongs to the root and body boxes and is painted outside any fragment's span.
            return Fail();
        }

        byte flags = _flags[x];
        int owner = _ownerFor[x], context = _contextFor[x];
        long phase = _phaseOf[x];
        // What the full walk learnt about the box from what it holds, which is not visited again here.
        bool inside = _blendInside[x], contentLater = _contentLater[x], bordersLater = _bordersLater[x];
        VisitCore(x, false);
        _blendInside[x] |= inside;
        _contentLater[x] |= contentLater;
        _bordersLater[x] |= bordersLater;
        if (_flags[x] != flags || _ownerFor[x] != owner || _contextFor[x] != context || _phaseOf[x] != phase)
        {
            return Fail();
        }

        if ((FragmentKind)_tree.KindOf(x) == FragmentKind.Box)
        {
            Box b = _boxes.Make(_tree.BoxOf(x));
            // A table that takes up or gives up the collapsing model moves its borders between its own stretch and its boxes'.
            if (bordersLater != (_journalBorders && b.Context == FormattingContext.Table && b.Values.BorderCollapse == BorderCollapseKind.Collapse))
            {
                return Fail();
            }

            // A box painted as a unit writes its own scopes with its items, so having them is no reason to refuse it (RewriteScoped checks that they stand).
            bool scoped = (flags & FlagAtomic) != 0;
            byte now = JournalFlagsOf(b, in b.Values, scoped);
            int was = _jflags[x];
            if (scoped && !b.Values.CreatesEffectContext)
            {
                was &= ~(JUnpatchable | JScroller);
            }
            else if (scoped)
            {
                was &= ~(JUnpatchable | JScroller | JSpecial);
            }

            if (scoped && b.Values.Control == Forms.ControlKind.TextArea)
            {
                was &= ~JSpecial;
            }

            if (((was | now) & (JUnpatchable | JSpecial | JBelow | JWhole)) != 0 || ((was | now) & JOutline) != 0 && _olStart[x] < 0
                || (_tree.HasGapRules && _tree.GapRulesOf(x, out _) > 0))
            {
                return Fail();
            }

            // A decoration is drawn with the text of the box's descendants, which is painted again with it.
            if (((was | now) & JDecoration) != 0)
            {
                if (!MarkDecoratedText(x, b))
                {
                    return Fail();
                }

                _jflags[x] = (byte)((_jflags[x] & ~JDecoration) | (now & JDecoration));
            }
        }

        return true;
    }

    // A picture or other replaced content that was painted as a unit with no scope of its own and nothing inside: its items can be painted again alone.
    private bool IsUnscopedLeaf(int f) => (_jflags[f] & ~JReported) == 0 && (_flags[f] & FlagStackingContext) == 0 && _tree.FirstChildOf(f) < 0
        && (FragmentKind)_tree.KindOf(f) == FragmentKind.Box && _boxes.Make(_tree.BoxOf(f)).Kind == BoxKind.Replaced;

    // A collapsed table's borders are drawn from the boxes in it, over its blocks: any box painted again in a table has them drawn again.
    private bool RewriteTableBorders(LayoutDelta? delta, DamageRegion damage)
    {
        if (!_journalBorders)
        {
            return true;
        }

        _borderTableCount = 0;
        for (int k = 0; k < _rCount; k++)
        {
            if ((FragmentKind)_tree.KindOf(_rList[k]) == FragmentKind.Box)
            {
                NoteBorderTables(_rList[k]);
            }
        }

        // Boxes that only moved inside a table are not marked, and its borders follow its rows and cells.
        for (int r = 0; delta is not null && r < delta.ShiftCount; r++)
        {
            NoteBorderTables(_tree.ParentOf(delta.ShiftFirstAt(r)));
        }

        for (int k = 0; k < _borderTableCount; k++)
        {
            int table = _borderTables[k];
            if (_olStart[table] < 0)
            {
                return false;
            }

            if (_olCount[table] == 0)
            {
                // A table with no borders to draw: it must still have none.
                int tail = _list.Count;
                PaintCollapsedBorders(table);
                bool none = _list.Count == tail;
                _list.TruncateTo(tail);
                if (!none)
                {
                    return false;
                }

                continue;
            }

            // Borders that now meet in another way can come out in another number of items, which the stretch is replaced with.
            int start = _olStart[table], built = _list.Count, entries = _patchCount;
            _list.BeginRewrite(start, _olCount[table], damage, true);
            PaintCollapsedBorders(table);
            if (_patchCount != entries || !_list.EndRewriteSplicing(built, damage, out bool spliced, out int newCount))
            {
                _list.TruncateTo(built);
                return false;
            }

            if (spliced)
            {
                // The stretch is no fragment's span: the table's own stands before it and stays.
                int own = _spanStart[table], ownCount = _spanCount[table];
                _splicedStretchEnd = start + _olCount[table];
                AfterSplice(table, start, newCount);
                _splicedStretchEnd = -1;
                _spanStart[table] = own;
                _spanCount[table] = ownCount;
                _olStart[table] = start;
                _olCount[table] = newCount;
            }
        }

        return true;
    }

    private void NoteBorderTables(int f)
    {
        for (int a = f; a >= 0; a = _tree.ParentOf(a))
        {
            if (!_bordersLater[a] || _borderTables.AsSpan(0, _borderTableCount).Contains(a))
            {
                continue;
            }

            if (_borderTableCount == _borderTables.Length)
            {
                Array.Resize(ref _borderTables, _borderTableCount * 2);
            }

            _borderTables[_borderTableCount++] = a;
        }
    }

    private bool WasTouched(int box)
    {
        for (int t = 0; t < _boxes.TouchedCount; t++)
        {
            if (_boxes.TouchedAt(t) == box)
            {
                return true;
            }
        }

        return false;
    }

    // Marks the text under a box whose decoration may have changed. False when some of that text is painted in a way a patch does not follow.
    private bool MarkDecoratedText(int x, Box box)
    {
        // Text Decoration 3 section 2: a block inside an inline box splits it, and the block's text, though decorated, is not below the inline's fragments.
        // That text is found under the block the inline stands in, which is looked through as far as a few hundred fragments.
        int root = x, left = int.MaxValue;
        if (box.Kind == BoxKind.Inline && !HoldsOnlyInlines(box.Node))
        {
            for (root = _tree.ParentOf(x); root >= 0 && IsAnonymousOrInline(root); root = _tree.ParentOf(root))
            {
            }

            if (root < 0)
            {
                return false;
            }

            left = MaxSplitInlineText;
        }

        for (int f = _tree.FirstChildOf(root); f >= 0;)
        {
            if (--left < 0)
            {
                return false;
            }

            if ((_jflags[f] & (JSpecial | JWhole)) != 0)
            {
                return false;
            }

            if ((FragmentKind)_tree.KindOf(f) == FragmentKind.Text)
            {
                Mark(f);
            }

            int next = _tree.FirstChildOf(f);
            while (next < 0 && f != root)
            {
                next = _tree.NextSiblingOf(f);
                f = _tree.ParentOf(f);
            }

            f = next;
        }

        return true;
    }

    private const int MaxSplitInlineText = 512;

    private bool IsAnonymousOrInline(int f)
    {
        if (_tree.BoxOf(f) < 0)
        {
            return true;
        }

        Box b = _boxes.Make(_tree.BoxOf(f));
        return b.Node.IsNull || b.Kind == BoxKind.Inline;
    }

    // Whether every element in this one is inline level or out of flow, looking at no more than a few hundred nodes.
    private bool HoldsOnlyInlines(StyledNode element)
    {
        if (element.IsNull)
        {
            return false;
        }

        int left = 256;
        for (StyledNode n = element.FirstChild; !n.IsNull;)
        {
            if (--left < 0)
            {
                return false;
            }

            Box b = _boxes.PrincipalBox(n);
            if (!b.IsNull && b.Kind is not (BoxKind.Inline or BoxKind.Text) && !b.IsAtomicInline && b.Values.Floating == FloatKind.None
                && b.Values.Position is not (PositionKind.Absolute or PositionKind.Fixed))
            {
                return false;
            }

            StyledNode next = b.IsNull || !b.IsAtomicInline ? n.FirstChild : default;
            while (next.IsNull && !n.IsNull && n.Index != element.Index)
            {
                next = n.NextSibling;
                n = n.Parent;
            }

            n = next;
        }

        return true;
    }

    // Painting a box again must report what painting it reported before, and no more: the diagnostics then stand as a full paint leaves them.
    private bool Rewrite(int x, DamageRegion damage)
    {
        int said = Diagnostics.Items.Count;
        bool ok = RewriteBoth(x, damage);
        int added = Diagnostics.Items.Count - said;
        bool reported = (_jflags[x] & JReported) != 0;
        if (ok && !reported && added == 0 && Diagnostics.Dropped == 0)
        {
            return true;
        }

        // A box painted as a unit paints what it holds too, whose reports are not its own.
        ok = ok && added == 1 && (_flags[x] & FlagAtomic) == 0 && Diagnostics.Dropped == 0 && Diagnostics.Items[said].Kind == DiagnosticKind.MissingResource;
        if (ok && !reported)
        {
            _jflags[x] |= JReported;
        }
        else
        {
            Diagnostics.Truncate(said);
        }

        return ok || Fail();
    }

    // A limit on work counts over the whole paint, so painting a part again would not stop where the full paint stops.
    private bool MetPaintLimit()
    {
        for (int k = 0; k < Diagnostics.Items.Count; k++)
        {
            if (Diagnostics.Items[k].Kind == DiagnosticKind.LimitExceeded)
            {
                return true;
            }
        }

        return false;
    }

    private int CountReporters()
    {
        int n = 0;
        if (Diagnostics.Items.Count != 0)
        {
            for (int i = 0; i < _n; i++)
            {
                n += (_jflags[i] & JReported) != 0 ? 1 : 0;
            }
        }

        return n;
    }

    private bool CanvasSaidTheSame(int said)
    {
        int added = Diagnostics.Items.Count - said;
        bool same = added == (_canvasReported ? 1 : 0) && Diagnostics.Dropped == 0 && (added == 0 || Diagnostics.Items[said].Kind == DiagnosticKind.MissingResource);
        Diagnostics.Truncate(said);
        return same;
    }

    // Ties what a full paint has just reported to the box it was painting.
    private void NoteReported(int f, int said)
    {
        int added = Diagnostics.Items.Count - said;
        if (added <= 0)
        {
            return;
        }

        _attributed += added;
        _jflags[f] |= JReported;
        if (added > 1 || Diagnostics.Items[said].Kind != DiagnosticKind.MissingResource)
        {
            // More than a patch can compare: the box paints with the page.
            _jflags[f] |= JSpecial;
        }
    }

    private bool RewriteBoth(int x, DamageRegion damage) => RewriteItems(x, damage) && RewriteOutline(x, damage);

    // The outline follows the box: its items are painted again over the ones the last paint wrote.
    private bool RewriteOutline(int x, DamageRegion damage)
    {
        if ((_jflags[x] & JOutline) == 0)
        {
            return true;
        }

        if (_olStart[x] < 0 || _olCount[x] <= 0)
        {
            return Fail();
        }

        _list.BeginRewrite(_olStart[x], _olCount[x], damage);
        PaintOutline(x);
        return _list.EndRewrite() || Fail();
    }

    private bool RewriteItems(int x, DamageRegion damage)
    {
        FragmentKind kind = (FragmentKind)_tree.KindOf(x);
        int start = _spanStart[x];
        if (start < 0)
        {
            // Lines hold no items; a box or text that painted nothing and had no entry cannot start now.
            return kind == FragmentKind.Line || (kind == FragmentKind.Text && (_flags[x] & FlagIsText) == 0);
        }

        int oldCount = _spanCount[x];
        if (oldCount == 0 && !EmptySpanFollowsItsPredecessor(x, start))
        {
            return false;
        }

        int tail = _list.Count;
        // Whether the items may come out in another number is known only for plain boxes and text; the rest must come out as they were.
        // A box painted as a unit is one of them while it has no scope of its own, neither as it stands (RewriteScoped tells) nor as it was painted: the items
        // that open a scope cannot be taken out apart from the ones that close it.
        bool plain = ((_flags[x] & FlagAtomic) == 0 || (_jflags[x] & JUnpatchable) == 0) && !PaintsEditingState(x);
        _list.BeginRewrite(start, oldCount, damage, plain);
        int entries = _patchCount;
        if ((_flags[x] & FlagAtomic) != 0)
        {
            if (RewriteScoped(x, start, tail, plain, damage))
            {
                return true;
            }

            // Replaced content with nothing under it is painted whole by entering it, so it may change its number of items: a broken image
            // that arrives trades its border and icon for the picture.
            if (_tree.FirstChildOf(x) >= 0 || _boxes.Make(_tree.BoxOf(x)).Kind != BoxKind.Replaced || PaintsEditingState(x))
            {
                _list.TruncateTo(tail);
                return false;
            }

            _list.TruncateTo(tail);
            _patchCount = entries;
            return RepaintLeaf(x, start, oldCount, damage);
        }

        if ((_flags[x] & FlagIsText) != 0)
        {
            PaintText(x);
        }
        else
        {
            PaintBoxDecoration(x);
        }

        // A box or text that now paints more or fewer items than before (a background that comes and goes with :hover) has its range replaced.
        bool canSplice = plain && _patchCount == entries;
        if (!canSplice)
        {
            bool exact = _list.EndRewrite();
            _list.TruncateTo(tail);
            return exact;
        }

        if (!_list.EndRewriteSplicing(tail, damage, out bool spliced, out int newCount))
        {
            _list.TruncateTo(tail);
            return false;
        }

        if (spliced)
        {
            AfterSplice(x, start, newCount);
        }

        return true;
    }

    // Paints again what entering a unit wrote: the scopes it opens (transform, opacity group, clip, scroll shift and the like) and its own decoration. What it
    // holds stays as painted, inside the scopes written again, and what leaving it writes is left alone. True when the items came out in the same kinds, ids and
    // nesting, so the list is what a full paint gives. A rewritten scope moves, clips or fades everything inside it, and the list damages what that changes.
    private bool RewriteScoped(int x, int start, int tail, bool plain, DamageRegion damage)
    {
        int entries = _patchCount, scopes = _scopes;
        _stack[0] = new Frame { Fragment = x, Phase = -1, Cursor = -1 };
        bool cull = _cullOn, cullClipped = _cullClippedOn;
        _cullOn = _cullClippedOn = false;
        Enter(0);
        _cullOn = cull;
        _cullClippedOn = cullClipped;
        ref Frame fr = ref _stack[0];

        // With no scope of its own a unit's items are its decoration alone, which may come out in another number like any box's (a shadow that comes and goes).
        bool exact, spliced = false;
        int newCount = 0;
        if (plain && _scopes == scopes && _patchCount == entries && _barCount[x] == 0 && !fr.Bars)
        {
            exact = _list.EndRewriteSplicing(tail, damage, out spliced, out newCount);
        }
        else
        {
            exact = _list.EndRewrite();
        }

        if (spliced)
        {
            AfterSplice(x, start, newCount);
        }

        _scopes = scopes;

        // The entries made again for scrolling and animation go over the ones on record.
        bool ok = exact;
        for (int k = entries; k < _patchCount && ok; k++)
        {
            int match = 0;
            while (match < entries && (_patch[match].Kind != _patch[k].Kind || _patch[match].Id != _patch[k].Id))
            {
                match++;
            }

            if (match == entries)
            {
                ok = false;
                break;
            }

            // A scroll scope that left content out keeps its margin, which holds only while the box itself stands as it did.
            double margin = _patch[match].CullMargin;
            float painted = _patch[match].CullTy;
            if (margin > 0 && !_patch[match].Range.Equals(_patch[k].Range))
            {
                ok = false;
                break;
            }

            _patch[match] = _patch[k];
            _patch[match].CullMargin = margin;
            _patch[match].CullTy = painted;
        }

        _patchCount = entries;
        if (!ok)
        {
            return false;
        }

        // The bars and the resize handle are written when the box is left.
        if (_barCount[x] > 0 || fr.Bars)
        {
            ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(x)).Values;
            return v.Ext.Resize == 0 && _barStart[x] >= 0 && _barCount[x] > 0 && RewriteBars(x, in v, damage);
        }

        return !_boxes.Styled.HasForeign || _boxes.Make(_tree.BoxOf(x)).Node is not { IsNull: false, ForeignTail: not null };
    }

    // Paints a childless replaced fragment again at the end of the list and moves the result over its old items.
    private bool RepaintLeaf(int x, int start, int oldCount, DamageRegion damage)
    {
        // Entering it opens the clip its children would be in; the item that closes it follows the fragment's own and is replaced with them.
        int closing = start + oldCount < _list.Count && _list[start + oldCount].Kind == ItemKind.PopClip
            && oldCount > 0 && _list[start + oldCount - 1].Kind is ItemKind.PushClipRect or ItemKind.PushClipRoundedRect ? 1 : 0;
        int end = start + oldCount + closing, unit = _unitEnd[x], first = _list.Count, entries = _patchCount;
        _list.RetireRange(start, end);
        _list.BeginStage(start);
        _stack[0] = new Frame { Fragment = x, Phase = -1, Cursor = -1 };
        Enter(0);
        ref Frame fr = ref _stack[0];
        bool plain = !(fr.Group || fr.Outer || fr.Host || fr.ClipProp || fr.ClampClip || fr.Scroll || fr.Bars || fr.Gutter || fr.FxOuter != 0 || fr.FxInner != 0 || fr.PreClips != 0)
            && fr.Clip == (closing == 1) && _patchCount == entries;
        if (plain && closing == 1)
        {
            _list.PopClip();
            _scopes--;
        }

        if (!_list.EndStage() || !plain)
        {
            _list.AbortStage(first);
            return false;
        }

        int added = _list.Count - first;
        _list.ReplaceRange(start, end, first, damage);
        AfterSplice(x, start, added - closing);
        if (unit >= end)
        {
            _unitEnd[x] = unit - end + start + added;
        }

        return true;
    }

    // A fragment that painted nothing stands nowhere in particular among the items of its neighbours, and earlier patches may have left its place before the
    // items of the fragment ahead of it. When it now paints items they go where the fragment before it that has items ends, as a full paint puts them; if the
    // record says another place, the page is painted in full. Anything unusual in between (another paint list, a scope of its own) is not judged here.
    private bool EmptySpanFollowsItsPredecessor(int x, int start)
    {
        long list = ListKeyOf(x, false);
        int g = PreviousInOrder(x);
        for (int steps = 0; g >= 0 && steps < 64; g = PreviousInOrder(g), steps++)
        {
            if (_spanStart[g] < 0 || _spanCount[g] == 0 || _hid[g] != 0)
            {
                continue;
            }

            if (list < 0 || ListKeyOf(g, false) != list || (_flags[g] & (FlagAtomic | FlagScroller | FlagSticky | FlagAnchor)) != 0 || !PlainJ((byte)(_jflags[g] & ~(JOutline | JWhole))))
            {
                return true;
            }

            return start == _spanStart[g] + _spanCount[g];
        }

        return true;
    }

    // Whether the fragment holds the selection, caret or composition of the control or host being edited: its items are written again from the editing view and must
    // come out in the number they were. Any other fragment (a row whose hover background comes and goes) may change its number of items while something is edited.
    private bool PaintsEditingState(int x)
    {
        if (_journalEditView is null && _hostEdit is null && _edit is null)
        {
            return false;
        }

        if (_journalEditView is not null && (x == _journalSelFragment || x == _journalCaretFragment))
        {
            return true;
        }

        if (_edit is not null && (x == _slotFragment || x == _caretFrag))
        {
            return true;
        }

        if (_hostEdit is null)
        {
            return _journalEditView is null && _edit is not null;
        }

        if (x == _hostCaretFragment)
        {
            return true;
        }

        int box = _tree.BoxOf(x);
        if (box < 0)
        {
            return true;
        }

        if (box == _hostCaretBox || box == _hostEmptyBox || box == _hostCompBox)
        {
            return true;
        }

        for (int i = 0; i < _hostEdit.SegmentCount; i++)
        {
            if (_hostSegBox[i] == box)
            {
                return true;
            }
        }

        return false;
    }

    // The painter's record of where each fragment's items stand, after the range of one fragment was replaced by another number of items. Fragments that
    // painted nothing at the point where the range begins stand before it or after it in paint order, and a fragment of the same list tells which.
    private void AfterSplice(int x, int start, int newCount)
    {
        int s = _list.SpliceStart, d = _list.SpliceDelta;
        bool insertion = _list.SpliceOldEnd == s;
        long phase = _phaseOf[x];
        bool sameListOrdered = (phase >> 40) is 2 or 3 or 4;
        for (int f = 0; f < _n; f++)
        {
            int j = _spanStart[f];
            if (j < 0 || f == x)
            {
                continue;
            }

            if (_spanCount[f] == 0 && j == s)
            {
                if (insertion)
                {
                    if (_splicedStretchEnd >= 0)
                    {
                        // What stands where the stretch ended comes after the table; what stands where it began is in the table.
                        _spanStart[f] = j >= _splicedStretchEnd ? j + d : j;
                    }
                    else if (sameListOrdered && _phaseOf[f] == phase)
                    {
                        // Fragments keep their slots when others come and go, so only the tree tells which comes first.
                        _spanStart[f] = PrecedesInTree(f, x) ? j : j + d;
                    }
                    else
                    {
                        _spanStart[f] = -1;
                    }
                }

                continue;
            }

            int m = _list.MapIndex(j);
            _spanStart[f] = m;
            if (m < 0)
            {
                _spanCount[f] = 0;
            }
        }

        for (int f = 0; f < _n; f++)
        {
            if (_unitEnd[f] > 0)
            {
                _unitEnd[f] = _list.MapIndexEnd(_unitEnd[f]);
            }

            if (_olStart[f] >= 0)
            {
                _olStart[f] = _list.MapIndex(_olStart[f]);
                if (_olStart[f] < 0)
                {
                    _olCount[f] = 0;
                }
            }

            if (_barStart[f] >= 0)
            {
                _barStart[f] = _list.MapIndex(_barStart[f]);
                if (_barStart[f] < 0)
                {
                    _barCount[f] = 0;
                }
            }
        }

        _canvasStart = _list.MapIndex(_canvasStart);
        _edCaretItem = _edCaretItem >= 0 ? _list.MapIndex(_edCaretItem) : -1;
        _caretItem = _caretItem >= 0 ? _list.MapIndex(_caretItem) : -1;
        _slotFirst = _slotFirst >= 0 ? _list.MapIndex(_slotFirst) : -1;
        _recolorFirst = _recolorFirst >= 0 ? _list.MapIndex(_recolorFirst) : -1;
        _edRecolorFirst = _edRecolorFirst >= 0 ? _list.MapIndex(_edRecolorFirst) : -1;
        _edSlotFirst = _edSlotFirst >= 0 ? _list.MapIndex(_edSlotFirst) : -1;
        _spanStart[x] = start;
        _spanCount[x] = newCount;
        _journalItems = _list.Count;
    }
}
