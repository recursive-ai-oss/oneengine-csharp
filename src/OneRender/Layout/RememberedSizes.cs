using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

/// <summary>
/// The last remembered size of each element with <c>contain-intrinsic-size: auto</c> (CSS Sizing 4 §5.2.1): the content box it had
/// at the last frame in which it did not skip its contents. A page keeps this from layout to layout.
/// </summary>
internal sealed partial class RememberedSizes
{
    private const int MaxEntries = 4096;

    internal struct Entry
    {
        /// <summary>The inline and the block size in the element's own writing mode; NaN for an axis that did not have <c>auto</c> when recorded.</summary>
        public double Width, Height;
    }

    // Kept by the element's node in the document, which stays the same when the styled tree is built again.
    private Dictionary<int, Entry> _sizes = new();

    public int Count => _sizes.Count;

    public bool TryGet(int node, out Entry entry) => _sizes.TryGetValue(node, out entry);

    public void Set(int node, Entry entry)
    {
        if (_sizes.Count < MaxEntries || _sizes.ContainsKey(node))
        {
            _sizes[node] = entry;
        }
    }

    public void Forget(int node) => _sizes.Remove(node);

    // The document's nodes were numbered anew; an element that left the document forgets.
    public void Renumber(ReadOnlySpan<int> oldToNew, HashSet<int>? left)
    {
        RenumberRelevance(oldToNew, left);
        if (_sizes.Count == 0)
        {
            return;
        }

        var moved = new Dictionary<int, Entry>(_sizes.Count);
        foreach (KeyValuePair<int, Entry> pair in _sizes)
        {
            int node = pair.Key;
            if (node < oldToNew.Length && oldToNew[node] >= 0 && left?.Contains(node) != true)
            {
                moved[oldToNew[node]] = pair.Value;
            }
        }

        _sizes = moved;
    }

    // Whether the box skips its contents: always under content-visibility: hidden, under auto while it is not relevant to the user.
    public static bool Skips(in ComputedValues v) =>
        v.ContentVisibility == ContentVisibilityKind.Hidden || v.AutoSkipped;

    /// <summary>The <c>contain-intrinsic-width</c> or <c>height</c> a contained box is sized with, NaN for none.</summary>
    public double Of(Box box, in ComputedValues v, bool width)
    {
        double length = width ? v.ContainIntrinsicWidth : v.ContainIntrinsicHeight;
        // A box laid out without `auto` drops what it had, before a frame is run, as Chrome 156 does (WPT css-sizing auto-006).
        if (_sizes.Count != 0 && v.RemembersSize == 0 && !box.Node.IsNull && !box.IsAnonymous)
        {
            Forget(box.Node.Tree!.SourceIndexOf(box.Node.Index));
        }

        if (_sizes.Count == 0 || (v.RemembersSize & (width ? 1 : 2)) == 0 || box.Node.IsNull || box.IsAnonymous
            || !TryGet(box.Node.Tree!.SourceIndexOf(box.Node.Index), out Entry e) || !Skips(in v))
        {
            return length;
        }

        // Which of the box's own axes is asked for: a box in a turned frame reads the page's the other way round.
        bool inline = width == (v.Frame == FlowFrame.HorizontalTb) == (v.OwnFrame == FlowFrame.HorizontalTb);
        double kept = inline ? e.Width : e.Height;
        return double.IsNaN(kept) ? length : kept;
    }
}
