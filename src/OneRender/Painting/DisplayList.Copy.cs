namespace OneRender.Painting;

public sealed partial class DisplayList
{
    /// <summary>
    /// Makes this list equal to <paramref name="source"/>: the same items with the same ids and payload. A host that draws on another
    /// thread than the one that paints hands that thread a copy, which costs far less than painting again. Storage is kept, so copying
    /// a list of the same shape allocates nothing.
    /// </summary>
    /// <param name="source">A complete list, with every push closed.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DisplayListException">The source has unclosed pushes.</exception>
    public void CopyFrom(DisplayList source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
        {
            return;
        }

        source.Validate();
        Clear();
        _count = source._count;
        _items.Grow(_count);
        source._items.CopyTo(0, in _items, 0, _count);
        _numCount = source._numCount;
        Take(ref _num, source._num, _numCount);
        _verbCount = source._verbCount;
        Take(ref _verbs, source._verbs, _verbCount);
        _coordCount = source._coordCount;
        Take(ref _coords, source._coords, _coordCount);
        _pathCount = source._pathCount;
        Take(ref _paths, source._paths, source._paths.Length);
        _gradientCount = source._gradientCount;
        Take(ref _gradients, source._gradients, _gradientCount);
        _stopCount = source._stopCount;
        Take(ref _stops, source._stops, _stopCount);
        _glyphCount = source._glyphCount;
        Take(ref _glyphIds, source._glyphIds, _glyphCount);
        Take(ref _glyphX, source._glyphX, _glyphCount);
        Take(ref _glyphY, source._glyphY, _glyphCount);
        Take(ref _glyphClusters, source._glyphClusters, _glyphCount);
        _textCount = source._textCount;
        Take(ref _text, source._text, _textCount);
        _faceCount = source._faceCount;
        Take(ref _faces, source._faces, _faceCount);
        Take(ref _faceHashes, source._faceHashes, _faceCount);
        _stringCount = source._stringCount;
        Take(ref _strings, source._strings, _stringCount);
        _handleCount = source._handleCount;
        Take(ref _handles, source._handles, _handleCount);
        _stateCount = source._stateCount;
        _states.Grow(_stateCount);
        source._states.CopyTo(0, in _states, 0, _stateCount);

        // The id table is probed by its length, so it is the same size as the source's.
        if (_table.Length != source._table.Length)
        {
            _table = new int[source._table.Length];
        }

        source._table.CopyTo(_table, 0);
        _requiredMinor = source._requiredMinor;
        _top = source._top;
        _depth = source._depth;
        _hash = source._hash;
        ReadsAroundRegion = source.ReadsAroundRegion;
        _spreads = source._spreads;
        IdSalt = source.IdSalt;
        Clashes = source.Clashes;
        FrameSerial = source.FrameSerial;
        SystemFonts = source.SystemFonts;
        PageFonts = source.PageFonts;
    }

    private static void Take<T>(ref T[] to, T[] from, int count)
    {
        if (to.Length < count)
        {
            to = new T[from.Length];
        }

        Array.Copy(from, to, count);
    }
}
