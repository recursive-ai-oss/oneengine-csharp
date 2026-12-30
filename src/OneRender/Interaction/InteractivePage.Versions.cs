using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// The page's own versions of its document, numbered by slot. Those the page reads are the one it shows, the one before it and the one
// the latest style flush made; an event being dispatched can hold older ones. The arrays of the rest are written again.
public sealed partial class InteractivePage
{
    private readonly List<WorkingSnapshot> _versions = [];
    private WorkingSnapshot? _madeVersion;

    // Arrays given up and not yet written again. The owner elements of gathered sheets stay on the arrays they were read from, so few
    // are made and they are not dropped one for another. A dispatch holds every version its flushes replace until it is over: as many are
    // kept as a keystroke's flushes take, so that each is written over an earlier one, not whole into new arrays.
    private const int MostSpares = 6;
    private readonly Stack<SlotColumns> _spares = new(MostSpares);

    // The version of the document as it stands, committed.
    private WorkingSnapshot VersionNow(CancellationToken ct)
    {
        MutableDocument md = _mutable!;
        if (_snap!.Version == md.Version)
        {
            return _snap;
        }

        if (_madeVersion is { } made && made.Version == md.Version)
        {
            return made;
        }

        // A caller of Snapshot() may have made it already: then no arrays are needed.
        if (md.LatestVersion is { } latest)
        {
            _madeVersion = latest;
            if (!_versions.Contains(latest))
            {
                _versions.Add(latest);
            }

            return latest;
        }

        if (_events.Depth == 0 && _holdReplaced == 0)
        {
            for (int i = _versions.Count - 1; i >= 0; i--)
            {
                WorkingSnapshot v = _versions[i];
                if (ReferenceEquals(v, _snap) || ReferenceEquals(v, _prevSnap) || ReferenceEquals(v, _madeVersion) || ReferenceEquals(v, _styleStep?.To)
                    || ReferenceEquals(v, _anchoredIn) || _replacedInDispatch.Contains(v) || _eventSnapshots.Contains(v))
                {
                    continue;
                }

                _versions.RemoveAt(i);
                if (v.Retire() is { } columns && _spares.Count < MostSpares)
                {
                    _spares.Push(columns);
                }
            }
        }

        _spares.TryPop(out SlotColumns? spare);

        _madeVersion = md.PageVersion(spare, _madeVersion ?? _snap, ct);
        _versions.Add(_madeVersion);
        return _madeVersion;
    }
}
