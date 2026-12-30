using System;

namespace RecursiveAI.OneEngine;

// The characters of a store: attribute values and character data, each contiguous and addressed by an offset and a length.
// They are kept in chunks small enough never to be large objects, so growing copies nothing. What is written is not moved,
// so a reader that holds the chunk table (a snapshot) goes on reading while more is added.
internal sealed class CharPool
{
    private const int Shift = 15; // an offset is a chunk's number and the place in it
    private const int ChunkChars = 1 << Shift; // 64 KB
    private const int Mask = ChunkChars - 1;

    // A longer run gets a chunk of its own, of its own length, so that little is left unused at the end of a shared one.
    private const int OwnChunk = ChunkChars / 4;
    private const int MaxChunks = 1 << (31 - Shift);

    private char[][] _chunks = new char[4][];
    private int _count;
    private int _shared = -1; // the chunk that short runs are added to
    private int _used; // of that chunk
    private long _capacity; // of the shared chunks, which start small for a small document

    public char[][] Chunks => _chunks;

    public static ReadOnlySpan<char> Read(char[][] chunks, int offset, int length) =>
        length == 0 ? default : chunks[offset >> Shift].AsSpan(offset & Mask, length);

    public ReadOnlySpan<char> AsSpan(int offset, int length) => Read(_chunks, offset, length);

    public Span<char> Writable(int offset, int length) => length == 0 ? default : _chunks[offset >> Shift].AsSpan(offset & Mask, length);

    public string ToString(int offset, int length) => new(AsSpan(offset, length));

    /// <summary>Makes room for a run and returns its offset, or -1 when the pool can take no more.</summary>
    public int TryReserve(int length)
    {
        if (length > OwnChunk)
        {
            return TryAddChunk(length) ? (_count - 1) << Shift : -1;
        }

        if (_shared < 0 || length > _chunks[_shared].Length - _used)
        {
            if (length == 0 && _shared < 0)
            {
                return 0;
            }

            int size = Math.Max(length, (int)Math.Clamp(_capacity, 256, ChunkChars));
            if (!TryAddChunk(size))
            {
                return -1;
            }

            _shared = _count - 1;
            _used = 0;
            _capacity += size;
        }

        // A full chunk has no place left that an offset could name; nothing is read at the offset of an empty run.
        int offset = length == 0 && _used == ChunkChars ? 0 : (_shared << Shift) + _used;
        _used += length;
        return offset;
    }

    // Whether more can be written right behind a run without moving it.
    public bool CanExtend(int offset, int length, int more) =>
        _shared >= 0 && offset >> Shift == _shared && (offset & Mask) + length == _used && more <= OwnChunk && more <= _chunks[_shared].Length - _used;

    // Whether the run at next begins where the run at offset ends: two offsets one apart can name two chunks.
    public static bool Follows(int offset, int length, int next) => next == offset + length && next >> Shift == offset >> Shift;

    private bool TryAddChunk(int size)
    {
        if (_count == MaxChunks)
        {
            return false;
        }

        if (_count == _chunks.Length)
        {
            Array.Resize(ref _chunks, _count * 2);
        }

        _chunks[_count++] = new char[size];
        return true;
    }
}
