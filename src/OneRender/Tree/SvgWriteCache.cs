using System;
using System.Collections.Generic;
using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

/// <summary>
/// The start tags one inline svg was last written with, so that writing it again does the work of an element's tag only where its
/// attributes or computed style changed. A tag is taken over only when everything it was made from is the same: nothing has to be told what
/// changed. Only tags that depend on nothing but the element, its computed style and the facts in <see cref="Begin"/> are kept.
/// </summary>
internal sealed class SvgWriteCache
{
    // Writings left alone after one that found little to take over: a drawing whose elements all change gains nothing from keeping them.
    private const int Rest = 8;

    private readonly Dictionary<int, Entry> _tags = [];
    private int _resting;
    private bool _judge;
    private (ColorValue Color, bool Dark, double Width, double Height, bool Unsized, bool Quirks) _drawing;

    /// <summary>True when the writing now under way neither takes over tags nor keeps them.</summary>
    public bool Resting { get; private set; }

    /// <summary>The tags taken over and written anew by the last writing.</summary>
    public int Reused { get; private set; }

    /// <summary>The tags the last writing made that can be taken over next time.</summary>
    public int Kept { get; private set; }

    public void Begin(ColorValue rootColor, bool dark, double refWidth, double refHeight, bool unsized, bool quirks)
    {
        // The writing that fills an empty cache finds nothing by its nature; the ones after it tell.
        if (_judge && Kept > Reused)
        {
            _tags.Clear();
            _resting = Rest;
        }

        var drawing = (rootColor, dark, refWidth, refHeight, unsized, quirks);
        if (!_drawing.Equals(drawing))
        {
            _tags.Clear();
            _drawing = drawing;
        }

        Resting = _resting > 0;
        _resting -= Resting ? 1 : 0;
        _judge = !Resting && _tags.Count > 0;

        Reused = Kept = 0;
    }

    /// <summary>Appends the kept tag of <paramref name="n"/> if it still stands. <paramref name="clip"/> is true when writing it took a clip serial.</summary>
    public bool TryAppend(StringBuilder sb, Node n, ComputedStyle style, out bool clip)
    {
        clip = false;
        if (!_tags.TryGetValue(n.Index, out Entry entry) || !ReferenceEquals(entry.Style, style) || !string.Equals(entry.Element, n.LocalName, StringComparison.Ordinal))
        {
            return false;
        }

        (string Name, string Value)[] attributes = entry.Attributes;
        int i = 0;
        foreach (Attr a in n.Attributes)
        {
            if (i == attributes.Length || !string.Equals(attributes[i].Name, a.QualifiedName, StringComparison.Ordinal) || !a.Value.SequenceEqual(attributes[i].Value))
            {
                return false;
            }

            i++;
        }

        if (i != attributes.Length)
        {
            return false;
        }

        sb.Append(entry.Tag);
        clip = entry.Clip;
        Reused++;
        return true;
    }

    /// <summary>Keeps what was just written of <paramref name="n"/>, from <paramref name="from"/> to the end of <paramref name="sb"/>.</summary>
    public void Keep(StringBuilder sb, int from, Node n, ComputedStyle style, bool clip)
    {
        var attributes = new List<(string, string)>();
        foreach (Attr a in n.Attributes)
        {
            attributes.Add((a.QualifiedName, a.Value.ToString()));
        }

        _tags[n.Index] = new Entry(style, n.LocalName, [.. attributes], sb.ToString(from, sb.Length - from), clip);
        Kept++;
    }

    /// <summary>Drops everything when elements that have left the drawing make up much of what is held.</summary>
    public void End(int nodes)
    {
        if (_tags.Count > nodes + 64)
        {
            _tags.Clear();
        }
    }

    private readonly record struct Entry(ComputedStyle Style, string Element, (string Name, string Value)[] Attributes, string Tag, bool Clip);
}
