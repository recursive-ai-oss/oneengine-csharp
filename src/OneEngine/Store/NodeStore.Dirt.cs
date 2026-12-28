namespace RecursiveAI.OneEngine;

public sealed partial class NodeStore
{
    private const uint SelfMask = 0xFFFF;
    private const int BelowShift = 16;

    /// <summary>
    /// Where the style engine has read <see cref="Changes"/> to. Public so that a style engine in another assembly can
    /// stand in; nothing else writes it.
    /// </summary>
    public long StyleCursor { get; set; }

    /// <summary>The engine <see cref="EnsureStyle"/> calls.</summary>
    public IStyleEngine? StyleEngine { get; set; }

    /// <summary>True when a style flush would have something to look at. Two compares: cheap enough for every read.</summary>
    public bool IsStyleStale =>
        Changes.Version != StyleCursor || ((_dirty[0] | (_dirty[0] >> BelowShift)) & (uint)(Dirt.Style | Dirt.StyleSubtree)) != 0;

    /// <summary>Makes the node's computed style current.</summary>
    public void EnsureStyle(int slot)
    {
        if (IsStyleStale)
        {
            StyleEngine?.Flush(slot);
        }
    }

    /// <summary>The node's own dirty bits.</summary>
    public Dirt DirtOf(int slot) => (Dirt)(_dirty[slot] & SelfMask);

    /// <summary>The bits set on any flat-tree descendant: a stage that finds none of its bits here skips the subtree.</summary>
    public Dirt DirtBelow(int slot) => (Dirt)(_dirty[slot] >> BelowShift);

    /// <summary>Marks a node, and "below" on its flat-tree ancestors up to the first that has it already.</summary>
    public void Invalidate(int slot, Dirt dirt)
    {
        uint bits = (uint)dirt;
        if ((_dirty[slot] & bits) == bits)
        {
            return;
        }

        _dirty[slot] |= bits;
        MarkAncestors(slot, bits);
    }

    /// <summary>Clears the node's own bits of a stage.</summary>
    public void Clean(int slot, Dirt dirt) => _dirty[slot] &= ~(uint)dirt;

    /// <summary>Clears the "below" bits of a stage, after the stage has visited and cleaned every marked descendant.</summary>
    public void CleanBelow(int slot, Dirt dirt) => _dirty[slot] &= ~((uint)dirt << BelowShift);

    private void MarkAncestors(int slot, uint bits)
    {
        uint below = bits << BelowShift;
        for (int p = _flatParent[slot]; p >= 0 && (_dirty[p] & below) != below; p = _flatParent[p])
        {
            _dirty[p] |= below;
        }
    }
}
