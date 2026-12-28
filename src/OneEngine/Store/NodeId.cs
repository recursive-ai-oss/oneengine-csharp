namespace RecursiveAI.OneEngine;

/// <summary>A node for life: its slot and the slot's generation. The default value is no node.</summary>
public readonly record struct NodeId(int Slot, int Generation)
{
    /// <summary>True for the default value. Generations start at 1.</summary>
    public bool IsNone => Generation == 0;

    /// <summary>The packed form, unique in one store; 0 for no node.</summary>
    public ulong Key => ((ulong)(uint)Generation << 32) | (uint)Slot;
}
