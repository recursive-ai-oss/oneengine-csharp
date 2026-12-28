namespace RecursiveAI.OneEngine.Layout;

/// <summary>A box: its slot in the box columns and the slot's generation. Anonymous boxes and fragmentation make boxes and nodes many to many.</summary>
public readonly record struct BoxId(int Slot, int Generation)
{
    /// <summary>True for no box.</summary>
    public bool IsNone => Generation == 0;
}

/// <summary>Why a flush is asked for: layout does no more than the answer needs.</summary>
public enum LayoutNeed
{
    /// <summary>The node's boxes and their positions.</summary>
    Geometry,

    /// <summary>Its scroll size and range.</summary>
    ScrollSize,

    /// <summary>Hit testing anywhere in the document.</summary>
    HitTest,

    /// <summary>Everything a frame needs.</summary>
    Frame,
}

/// <summary>Brings layout up to date, style first.</summary>
public interface ILayoutEngine
{
    /// <summary>Makes the answers about a node current. A clean document returns at once.</summary>
    void EnsureLayout(int slot, LayoutNeed need);

    /// <summary>The node's principal box, or no box. The boxes' <c>Source</c> column points back.</summary>
    BoxId PrincipalBox(int slot);
}
