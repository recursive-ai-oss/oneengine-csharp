using System.Collections.Generic;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender;

public sealed partial class HtmlPage
{
    // The elements of a top layer that changed and is not shown yet, by document index.
    private readonly List<int> _topMembers = [];
    private bool _topLayerChanged;

    /// <summary>The next restyle in place shows the top layer with these elements in it.</summary>
    internal void NoteTopLayerChange(IReadOnlyList<int> members)
    {
        _topMembers.Clear();
        _topMembers.AddRange(members);
        _topLayerChanged = true;
    }

    // Called before the restyle: the elements that are or were in the top layer take their place in it, or lose it.
    // The styled node of an element's ::backdrop box, -1 without one.
    internal int BackdropOf(int owner) => _front?.BackdropOf(owner) ?? -1;

    private void MarkTopLayerDirty()
    {
        if (_topLayerChanged)
        {
            _front!.MarkTopLayerDirty(_topMembers);
        }
    }

    // Called after the restyle, with the elements' new styles: the ::backdrop boxes come, go and are styled.
    private void SyncTopLayer(StyleSource styles)
    {
        if (_front!.HasBackdropOwners)
        {
            _front.SyncBackdrops(styles);
            _updater!.Restyle();
        }
    }

    /// <summary>
    /// Works out again what is inert after an <c>inert</c> attribute came or went: it reaches every element below, which a restyle in place
    /// does not visit.
    /// </summary>
    internal void RefreshInert(StyleSource styles) => _front?.RefreshInert(styles.Document);

    // Called after the boxes were brought up to date: what a modal blocks may have changed.
    private void SettleTopLayer(StyleSource styles)
    {
        if (_topLayerChanged)
        {
            _topLayerChanged = false;
            _front!.RefreshInert(styles.Document);
        }
    }
}
