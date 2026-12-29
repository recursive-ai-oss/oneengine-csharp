using System;
using OneRender.Forms;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    /// <summary>
    /// Where a range of the value of a text <c>input</c> or a <c>textarea</c> is shown, in viewport coordinates, as
    /// <c>Range.getClientRects()</c> answers for text of the page: one rectangle per line for the characters from <paramref name="start"/> to
    /// <paramref name="end"/>, moved by the field's own scrolling and not clipped to the field. A collapsed range gives one zero-width
    /// rectangle where the caret would stand.
    /// </summary>
    /// <param name="control">The field.</param>
    /// <param name="start">UTF-16 offset into the value; clamped to it.</param>
    /// <param name="end">The offset the range ends before; at least <paramref name="start"/>, clamped likewise.</param>
    /// <param name="rects">Receives the rectangles; extra ones are dropped.</param>
    /// <returns>The number written; 0 for anything that is not a text field or shows no box.</returns>
    public int GetTextControlRangeRects(Node control, int start, int end, Span<Rect> rects)
    {
        FlushPending();
        control = Renode(control);
        if (control.IsNull || rects.IsEmpty || !IsEditableText(control))
        {
            return 0;
        }

        StyledNode styled = _page.Styled.FindBySource(control.Index);
        if (styled.IsNull)
        {
            return 0;
        }

        Box box = _page.Boxes.PrincipalBox(styled);
        Fragment frag = _page.Fragments.FragmentOf(box);
        StyledNode text = TextControls.ValueNode(styled);
        if (frag.IsNull || text.IsNull)
        {
            return 0;
        }

        ref readonly ComputedValues cv = ref box.Values;
        bool multiline = HtmlFrontEnd.Classify(control) == ControlKind.TextArea;
        var g = new TextGeometry(_page.Fragments, styled, text, FormMetrics.LineSpacing(_page.Options.Fonts, in cv, withGap: false), multiline);
        int length = GetValue(control).Length;
        start = Math.Clamp(start, 0, length);
        end = Math.Clamp(end, start, length);

        double sx = 0, sy = 0;
        if (multiline)
        {
            (sx, sy) = _page.Scroll.GetOffset(_page.Fragments, box);
        }
        else if (SessionFor(control, create: false) is { } session)
        {
            sx = session.View.ScrollX;
        }

        int count = 0;
        if (start == end)
        {
            if (g.TryCaret(start, out double x, out double y, out double h))
            {
                rects[count++] = new Rect(x, y, 0, h);
            }
        }
        else
        {
            count = g.RangeRects(start, end, rects);
        }

        for (int i = 0; i < count; i++)
        {
            Rect r = rects[i];
            rects[i] = _hits.ToViewport(frag, new Rect(r.X - sx, r.Y - sy, r.Width, r.Height));
        }

        return count;
    }

    /// <summary><see cref="GetTextControlRangeRects(Node, int, int, Span{Rect})"/> for a field of the mutable document.</summary>
    /// <param name="control">The field.</param>
    /// <param name="start">UTF-16 offset into the value.</param>
    /// <param name="end">The offset the range ends before.</param>
    /// <param name="rects">Receives the rectangles.</param>
    /// <returns>The number written; 0 when the page does not show the field.</returns>
    public int GetTextControlRangeRects(MutableNode control, int start, int end, Span<Rect> rects)
    {
        FlushPending();
        return GetTextControlRangeRects(NodeOf(control), start, end, rects);
    }
}
