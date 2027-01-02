using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OneRender.Style;

namespace OneRender.Tree;

[Flags]
internal enum DrawingContent : byte
{
    None = 0,
    Text = 1,
    Definitions = 2,
}

// The markup of an inline svg is what its painting and hit testing read, and nothing of layout does. A restyle that only changes a
// drawing notes it here and the markup is written when first read, so that the flushes script forces between two paints write it once.
public sealed partial class StyledTree
{
    // With each, who writes it and the style it was restyled to, which an animation may have moved the node away from by the time it is
    // written; the markup is of the cascaded style, as when written at once.
    private Dictionary<int, (HtmlFrontEnd Writer, ComputedValues Style)>? _unwritten;

    // For a drawing ever left unwritten: a number that moves with each change of it, which its markup cannot be asked for.
    private Dictionary<int, int>? _drawingStamps;
    private int _stamps;

    /// <summary>For tests: how many drawings are waiting to be written.</summary>
    internal int UnwrittenDrawings => _unwritten?.Count ?? 0;

    // What the waiting drawings hold that is asked for without writing them.
    private Dictionary<int, DrawingContent>? _unwrittenContent;

    internal void LeaveUnwritten(int node, HtmlFrontEnd writer, StyleId style, DrawingContent content)
    {
        (_unwrittenContent ??= [])[node] = content;
        (_unwritten ??= [])[node] = (writer, Styles[style]);
        (_drawingStamps ??= [])[node] = ++_stamps;
        ReplacedChanges++;
    }

    /// <summary>The markup last written, which may be behind: for asking what kind of content a drawing has had.</summary>
    internal string? WrittenSourceOf(int i) => _src[i];

    internal bool IsUnwritten(int i) => _unwritten?.ContainsKey(i) == true;

    /// <summary>Whether the drawing may hold text, which is drawn with the page's fonts, told without writing it.</summary>
    internal bool DrawsText(int i) =>
        IsUnwritten(i) ? (_unwrittenContent![i] & DrawingContent.Text) != 0 : _src[i]?.Contains("<text", StringComparison.Ordinal) != false;

    /// <summary>Whether the drawing holds a filter, clip path or mask, which boxes anywhere may refer to, told without writing it.</summary>
    internal bool DrawsDefinitions(int i) =>
        IsUnwritten(i) ? (_unwrittenContent![i] & DrawingContent.Definitions) != 0 : HtmlFrontEnd.HasSvgDefs(_src[i]);

    /// <summary>A value that changes whenever what the node shows of its replaced content does, without writing a drawing.</summary>
    internal int ShownStamp(int i) =>
        _drawingStamps is not null && _drawingStamps.TryGetValue(i, out int stamp) ? stamp : RuntimeHelpers.GetHashCode(_src[i]);

    /// <summary>Writes every waiting drawing: before a painting, which reads them while it walks the styles writing one may add to.</summary>
    internal void WriteDrawings()
    {
        while (_unwritten is { Count: > 0 })
        {
            using Dictionary<int, (HtmlFrontEnd, ComputedValues)>.Enumerator first = _unwritten.GetEnumerator();
            first.MoveNext();
            Write(first.Current.Key);
        }
    }

    private void Write(int node)
    {
        if (_unwritten!.Remove(node, out (HtmlFrontEnd Writer, ComputedValues Style) waiting))
        {
            waiting.Writer.WriteDrawing(this, node, Styles.Derive(StyleOf(node), in waiting.Style));
        }
    }

    private void ForgetDrawing(int node)
    {
        _unwritten?.Remove(node);
        _drawingStamps?.Remove(node);
    }
}
