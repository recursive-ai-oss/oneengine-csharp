using OneRender.Style;

namespace OneRender.Tree;

// CSS Display 3 §7, run-in layout: a run-in sequence (run-in boxes and the white space and out-of-flow boxes between them) that is
// immediately followed by a block box that does not establish a new block formatting context is re-parented into that block, before the
// block's other content (after its marker), recursing into the deepest first block of the same kind.
public sealed partial class BoxTree
{
    // Set while a build has made a run-in box. Moving boxes into another box's subtree is not undone by partial regeneration, so such a
    // tree is generated again from scratch when its structure changes.
    private bool _runInSeen;

    // Whether each run-in looked at so far runs in, and the run-ins of the sequence being looked at. One look settles a whole sequence,
    // so a long one is walked once.
    private readonly Dictionary<int, bool> _runsIn = new();
    private readonly List<int> _runInSequence = new();

    // Set while a build has put a table part directly in an inline box (see Visit).
    private bool _inlineTableParts;

    private bool IsRunInStyle(int box) => Styled.Styles[new StyleId(_style[box])].Display.IsRunIn;

    // Whether the run-in element at styled node s has a block to run into. CSS Display 3 §7 keeps one that has none inline-level, inside an
    // anonymous block with the inline content after it. No browser implements that, and the tests written for run-in expect the rule of
    // the CSS 2.1 drafts (section 9.2.3): a run-in that holds a block box, or that no block follows, is a block box itself. That rule is
    // followed here. Where the answer is not plain from the styles, the run-in is kept and RunInFixup decides on the boxes.
    private bool RunsIn(int s)
    {
        if (_runsIn.TryGetValue(s, out bool known))
        {
            return known;
        }

        _runInSequence.Clear();
        _runInSequence.Add(s);
        bool runs = false;
        if (!HoldsBlock(s))
        {
            for (int n = Styled.NextSiblingOf(s); n >= 0; n = Styled.NextSiblingOf(n))
            {
                ref readonly ComputedValues v = ref Styled.Styles[Styled.StyleOf(n)];
                if ((StyledNodeKind)Styled.KindOf(n) == StyledNodeKind.Text)
                {
                    if (IsCollapsibleWhiteSpace(Styled.TextOf(n), v.WhiteSpaceCollapse))
                    {
                        continue;
                    }

                    break;
                }

                DisplayType d = v.Display;
                if (d.IsNone || v.IsOutOfFlow || v.Floating != FloatKind.None)
                {
                    continue;
                }

                if (d.IsRunIn && !HoldsBlock(n))
                {
                    _runInSequence.Add(n);
                    continue;
                }

                runs = d.IsContents || (!d.IsRunIn && Styled.ReplacedOf(n) == ReplacedKind.None && d.Outside == OuterDisplay.Block
                    && d.Inside == InnerDisplay.Flow && !StartsFormattingContext(in v));
                break;
            }
        }

        foreach (int r in _runInSequence)
        {
            _runsIn[r] = runs;
        }

        return runs;
    }

    private bool HoldsBlock(int s)
    {
        for (int c = Styled.FirstChildOf(s); c >= 0; c = Styled.NextSiblingOf(c))
        {
            if ((StyledNodeKind)Styled.KindOf(c) == StyledNodeKind.Text)
            {
                continue;
            }

            ref readonly ComputedValues v = ref Styled.Styles[Styled.StyleOf(c)];
            if (v.Display is { IsNone: false, IsRunIn: false, Outside: OuterDisplay.Block } && !v.IsOutOfFlow && v.Floating == FloatKind.None)
            {
                return true;
            }
        }

        return false;
    }

    // A block with such a style is not one to run into.
    private static bool StartsFormattingContext(in ComputedValues v) => v.Floating != FloatKind.None || v.IsScrollContainer
        || v.HasLayoutOrPaintContainment || v.IsMulticol || v.IsQueryContainer || v.Position is PositionKind.Absolute or PositionKind.Fixed;

    // A run-in box that can run in: whole (not split around a block), with no run-in inside it (CSS Display 3 §7: it behaves as an
    // inline-level box, and one that holds a block or another run-in is left where it is).
    private bool IsEligibleRunIn(int b)
    {
        if ((BoxKind)_kind[b] is not (BoxKind.Inline or BoxKind.Replaced) || _nextPiece[b] >= 0 || (_flags[b] & (ushort)(BoxTraits.Continuation | BoxTraits.OutOfFlow)) != 0 || !IsRunInStyle(b))
        {
            return false;
        }

        // A run-in inside this one stops it from running in. Walk the subtree with the parent links instead of recursing.
        int c = _first[b];
        while (c >= 0)
        {
            // Text boxes share their parent's style row, so only element boxes count.
            if ((BoxKind)_kind[c] != BoxKind.Text && IsRunInStyle(c))
            {
                return false;
            }

            if (_first[c] >= 0)
            {
                c = _first[c];
                continue;
            }

            while (c >= 0 && c != b && _next[c] < 0)
            {
                c = _parent[c];
            }

            if (c < 0 || c == b)
            {
                break;
            }

            c = _next[c];
        }

        return true;
    }

    // The block a run-in sequence runs into: block-level, in flow, a block container that does not start a new block formatting context.
    private bool IsRunInTarget(int b)
    {
        if ((BoxKind)_kind[b] != BoxKind.Container || (BoxLevel)_level[b] != BoxLevel.Block || (FormattingContext)_ctx[b] != FormattingContext.Block || IsNeutral(b))
        {
            return false;
        }

        return !StartsFormattingContext(in Styled.Styles[new StyleId(_style[b])]);
    }

    private void RunInFixup(int parent)
    {
        for (int c = _first[parent]; c >= 0;)
        {
            if (!IsEligibleRunIn(c))
            {
                c = _next[c];
                continue;
            }

            int head = c;
            int lastRun = c;
            int k = _next[c];
            while (k >= 0)
            {
                if (IsNeutral(k) || IsCollapsibleWhiteSpace(k) || IsEligibleRunIn(k))
                {
                    if (!IsNeutral(k) && !IsCollapsibleWhiteSpace(k))
                    {
                        lastRun = k;
                    }

                    k = _next[k];
                    continue;
                }

                break;
            }

            if (k < 0 || !IsRunInTarget(k))
            {
                c = k;
                continue;
            }

            // White space between the last run-in and the block collapses away, as it did between block-level siblings; out-of-flow boxes
            // there travel with the sequence.
            for (int w = _next[lastRun]; w != k;)
            {
                int nw = _next[w];
                if (!IsNeutral(w) && IsCollapsibleWhiteSpace(w))
                {
                    Discard(w);
                }

                w = nw;
            }

            int tail = _prev[k];
            Relink(parent, head, tail, k);
            c = k;
        }
    }

    // Moves the siblings head..tail (just before `after`) out of `parent` and into the deepest block that starts the block `after`.
    private void Relink(int parent, int head, int tail, int after)
    {
        int before = _prev[head];
        if (before >= 0)
        {
            _next[before] = after;
        }
        else
        {
            _first[parent] = after;
        }

        _prev[after] = before;
        _prev[head] = -1;
        _next[tail] = -1;

        int target = after;
        int guard = 0;
        while (true)
        {
            int f = SkipMarkers(_first[target]);
            if (((BoxTraits)_flags[target] & BoxTraits.HasBlockChild) == 0 || guard++ > MaxMarkerDepth)
            {
                break;
            }

            while (f >= 0 && IsNeutral(f))
            {
                f = _next[f];
            }

            if (f >= 0 && IsRunInTarget(f))
            {
                target = f;
                continue;
            }

            // The block holds block-level boxes only and the first is not one to run into: the sequence gets an anonymous block.
            StyleId style = Styled.Styles.GetAnonymous(new StyleId(_style[target]), DisplayType.Block);
            int anon = NewBox(BoxKind.Container, BoxLevel.Block, FormattingContext.Block, BoxTraits.Anonymous, style, -1, -1);
            if (anon < 0)
            {
                // At the box limit: leave the sequence in the block as it is.
                InsertBefore(target, SkipMarkers(_first[target]), head, tail);
                return;
            }

            _childLayout[anon] = (byte)ChildLayout.Inline;
            InsertBefore(target, SkipMarkers(_first[target]), anon, anon);
            _first[anon] = head;
            _last[anon] = tail;
            for (int x = head; x >= 0; x = _next[x])
            {
                _parent[x] = anon;
            }

            return;
        }

        InsertBefore(target, SkipMarkers(_first[target]), head, tail);
        _childLayout[target] = (byte)ChildLayout.Inline;
    }

    private int SkipMarkers(int c)
    {
        while (c >= 0 && (_flags[c] & (ushort)(BoxTraits.OutsideMarker | BoxTraits.RichMarker)) != 0)
        {
            c = _next[c];
        }

        return c;
    }

    // Puts the chain head..tail among target's children before `at` (at the end for -1).
    private void InsertBefore(int target, int at, int head, int tail)
    {
        int prev = at >= 0 ? _prev[at] : _last[target];
        _prev[head] = prev;
        _next[tail] = at;
        if (prev >= 0)
        {
            _next[prev] = head;
        }
        else
        {
            _first[target] = head;
        }

        if (at >= 0)
        {
            _prev[at] = tail;
        }
        else
        {
            _last[target] = tail;
        }

        for (int x = head; x >= 0; x = x == tail ? -1 : _next[x])
        {
            _parent[x] = target;
        }
    }
}
