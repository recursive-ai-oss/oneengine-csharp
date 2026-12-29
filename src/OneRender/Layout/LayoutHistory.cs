namespace OneRender.Layout;

// What the layouts since a paint changed, taken together. A script that reads geometry between two edits lays the page out more than
// once before the next paint, and each layout tells only what it changed itself. Deltas that keep every fragment at its index add up:
// a fragment that differs from what was painted differs in one of them. Anything else ends the record, and the paint starts afresh.
internal sealed class LayoutHistory
{
    private int _from = -1, _to = -1, _count;
    private int[] _index = new int[16];
    private byte[] _flags = [];
    private LayoutDelta? _sum;

    // The list was painted from the tree at this version.
    internal void Painted(int version)
    {
        Clear();
        _from = _to = version;
    }

    internal void Broken() => _from = -1;

    // A flush took the tree from one version to another.
    internal void Add(int before, int after, LayoutDelta delta)
    {
        if (_from < 0 || after == before)
        {
            return;
        }

        if (before != _to || after != before + 1 || !delta.Aligned || delta.ShiftCount != 0 || delta.ReshapeRoot >= 0)
        {
            Broken();
            return;
        }

        for (int k = 0; k < delta.Count; k++)
        {
            int i = delta.IndexAt(k);
            if (i >= _flags.Length)
            {
                Array.Resize(ref _flags, Math.Max(i + 1, _flags.Length * 2));
            }

            if (_flags[i] == 0)
            {
                if (_count == _index.Length)
                {
                    Array.Resize(ref _index, _count * 2);
                }

                _index[_count++] = i;
            }

            _flags[i] |= delta.FlagsAt(k);
        }

        _to = after;
    }

    // The sum of the layouts that took a list painted at <paramref name="painted"/> to <paramref name="version"/>, or null when the record does
    // not cover them.
    internal LayoutDelta? Since(int painted, int version)
    {
        if (_from != painted || _to != version)
        {
            return null;
        }

        _sum ??= new LayoutDelta();
        _sum.Reset(true);
        for (int k = 0; k < _count; k++)
        {
            _sum.Add(_index[k], _flags[_index[k]]);
        }

        return _sum;
    }

    private void Clear()
    {
        for (int k = 0; k < _count; k++)
        {
            _flags[_index[k]] = 0;
        }

        _count = 0;
    }
}
