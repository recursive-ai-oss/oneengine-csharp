using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml;

public sealed partial class Document
{
    private ShadowData? _shadow;
    private LiveSiblings? _liveSiblings;

    internal LiveSiblings LiveSiblings => _liveSiblings ??= new LiveSiblings();

    /// <summary>
    /// Slot assignments for the mutable layer's manual slot assignment: slot index to the indices of the nodes
    /// assigned to it, in order. Null for a parsed document.
    /// </summary>
    internal IReadOnlyDictionary<int, int[]>? ManualSlotAssignments { get; set; }

    /// <summary>Forgets the side tables built from the columns; a live view calls this when its tree changed.</summary>
    internal void ResetLiveTables()
    {
        System.Threading.Volatile.Write(ref _shadow, null);
        _liveSiblings?.Forget();
        ResetIndex();
        _order = null;
    }

    /// <summary>Takes over the earlier snapshot's slot assignments, when it built them; for a later version that slots the same.</summary>
    internal void InheritShadow(Document earlier)
    {
        if (Volatile.Read(ref earlier._shadow) is { HasRoots: true } s)
        {
            _shadow = s.Over(Arena);
        }
    }

    /// <summary>The slot assignments and flat tree navigation of this snapshot; built on first use.</summary>
    internal ShadowData Shadow
    {
        get
        {
            ShadowData? s = Volatile.Read(ref _shadow);
            if (s is null)
            {
                s = ShadowData.Build(this);
                s = Interlocked.CompareExchange(ref _shadow, s, null) ?? s;
            }

            return s;
        }
    }
}
