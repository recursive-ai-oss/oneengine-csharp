using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// Collects the characters of a serialization in one pooled array, so that the only large allocation is the result. A
/// <see cref="System.Text.StringBuilder"/> keeps a large text in chunks it allocates anew each time.
/// </summary>
internal sealed class MarkupWriter
{
    private const int FirstChars = 256;

    private char[] _chars = [];
    private int _length;

    // What the last serialization on this writer came to: a page that reads its markup again reads about as much.
    private int _expected = FirstChars;

    public void Start()
    {
        _chars = ArrayPool<char>.Shared.Rent(_expected);
        _length = 0;
    }

    public string Finish()
    {
        string result = new(_chars, 0, _length);
        ArrayPool<char>.Shared.Return(_chars);
        _chars = [];
        _expected = Math.Max(FirstChars, _length);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MarkupWriter Append(char c)
    {
        if (_length == _chars.Length)
        {
            Grow(1);
        }

        _chars[_length++] = c;
        return this;
    }

    public MarkupWriter Append(ReadOnlySpan<char> s)
    {
        if (s.Length > _chars.Length - _length)
        {
            Grow(s.Length);
        }

        s.CopyTo(_chars.AsSpan(_length));
        _length += s.Length;
        return this;
    }

    public MarkupWriter Append(string? s) => Append(s.AsSpan());

    private void Grow(int more)
    {
        // Past the longest array the sum wraps, and the pool refuses a negative length.
        int needed = checked(_length + more);
        char[] next = ArrayPool<char>.Shared.Rent(Math.Max(needed, (int)Math.Min(Array.MaxLength, _chars.Length * 2L)));
        _chars.AsSpan(0, _length).CopyTo(next);
        ArrayPool<char>.Shared.Return(_chars);
        _chars = next;
    }
}
