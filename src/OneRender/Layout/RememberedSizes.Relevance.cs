namespace OneRender.Layout;

// Why a content-visibility: auto element is relevant to the user (CSS Contain 2 §4.3). None of these set: it skips its contents.
[Flags]
internal enum Relevance : byte
{
    None = 0,
    Near = 1,
    Focused = 2,
    Selected = 4,
    TopLayer = 8,
    Anchoring = 16,
}

internal sealed partial class RememberedSizes
{
    // Elements whose proximity to the viewport has been determined, by node. One that is not here does not skip.
    private Dictionary<int, Relevance> _relevance = new();

    public bool TryGetRelevance(int node, out Relevance relevance) => _relevance.TryGetValue(node, out relevance);

    public bool IsSkipped(int node) => _relevance.Count != 0 && _relevance.TryGetValue(node, out Relevance r) && r == Relevance.None;

    public void SetRelevance(int node, Relevance relevance) => _relevance[node] = relevance;

    // The state changes not told yet; the event is fired at the next frame. Bounded: a host that runs no frames keeps the newest.
    private readonly Queue<(int Node, bool Skipped)> _stateChanges = new();

    public int PendingStateChanges => _stateChanges.Count;

    public void QueueStateChange(int node, bool skipped)
    {
        if (_stateChanges.Count >= MaxEntries)
        {
            _stateChanges.Dequeue();
        }

        _stateChanges.Enqueue((node, skipped));
    }

    public bool TryTakeStateChange(out int node, out bool skipped)
    {
        bool any = _stateChanges.TryDequeue(out (int Node, bool Skipped) change);
        (node, skipped) = change;
        return any;
    }

    // Forgets the elements that are no longer auto or have no box.
    public bool HasRelevance => _relevance.Count > 0;

    public void KeepRelevance(HashSet<int> nodes)
    {
        foreach (int node in _relevance.Keys)
        {
            if (!nodes.Contains(node))
            {
                _relevance.Remove(node);
            }
        }
    }

    private void RenumberRelevance(ReadOnlySpan<int> oldToNew, HashSet<int>? left)
    {
        for (int i = _stateChanges.Count; i > 0; i--)
        {
            (int node, bool skipped) = _stateChanges.Dequeue();
            if (node < oldToNew.Length && oldToNew[node] >= 0 && left?.Contains(node) != true)
            {
                _stateChanges.Enqueue((oldToNew[node], skipped));
            }
        }

        if (_relevance.Count == 0)
        {
            return;
        }

        var moved = new Dictionary<int, Relevance>(_relevance.Count);
        foreach (KeyValuePair<int, Relevance> pair in _relevance)
        {
            int node = pair.Key;
            if (node < oldToNew.Length && oldToNew[node] >= 0 && left?.Contains(node) != true)
            {
                moved[oldToNew[node]] = pair.Value;
            }
        }

        _relevance = moved;
    }
}
