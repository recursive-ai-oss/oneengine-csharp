using System;
using System.Collections.Generic;
using System.Text;

namespace OneRender.Style;

/// <summary>An immutable <c>font-family</c> list: family names in order, generic keywords lower-cased (CSS Fonts 4 §2.1).</summary>
public sealed class FontFamilyList : IEquatable<FontFamilyList>
{
    private readonly string[] _names;
    private readonly bool[] _generic;
    private int _hash;

    internal FontFamilyList(string[] names, bool[] generic)
    {
        _names = names;
        _generic = generic;
    }

    /// <summary>The initial value: <c>serif</c>, the user agent's default family.</summary>
    public static FontFamilyList Default { get; } = new(["serif"], [true]);

    /// <summary>The number of entries; at least 1.</summary>
    public int Count => _names.Length;

    /// <summary>The family name or generic keyword at <paramref name="index"/>.</summary>
    /// <param name="index">0 up to <see cref="Count"/> exclusive.</param>
    public string this[int index] => _names[index];

    /// <summary>Whether the entry at <paramref name="index"/> is a generic family keyword.</summary>
    /// <param name="index">0 up to <see cref="Count"/> exclusive.</param>
    public bool IsGeneric(int index) => _generic[index];

    /// <summary>The list as CSS text.</summary>
    public string ToCss()
    {
        var parts = new string[_names.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = _generic[i] || (IsPlainIdentifierRun(_names[i]) && !_names[i].Contains(' ', StringComparison.Ordinal)) ? _names[i] : "\"" + _names[i].Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        }

        return string.Join(", ", parts);
    }

    private static bool IsPlainIdentifierRun(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        foreach (string word in name.Split(' '))
        {
            if (word.Length == 0 || char.IsAsciiDigit(word[0]) || (word[0] == '-' && (word.Length == 1 || char.IsAsciiDigit(word[1]))))
            {
                return false;
            }

            foreach (char c in word)
            {
                if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c > 0x7F))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <inheritdoc />
    public bool Equals(FontFamilyList? other)
    {
        if (other is null || other._names.Length != _names.Length)
        {
            return false;
        }

        for (int i = 0; i < _names.Length; i++)
        {
            if (!string.Equals(_names[i], other._names[i], StringComparison.Ordinal) || _generic[i] != other._generic[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as FontFamilyList);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        // Every computed style that is looked up hashes its font list, and a utility framework lists a dozen names: hashed once.
        if (_hash == 0)
        {
            var h = new HashCode();
            foreach (string n in _names)
            {
                h.Add(n, StringComparer.Ordinal);
            }

            int code = h.ToHashCode();
            _hash = code == 0 ? 1 : code;
        }

        return _hash;
    }

    /// <inheritdoc />
    public override string ToString() => ToCss();
}
