using System;
using System.Collections.Generic;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Fuzz;

/// <summary>
/// Framesets from untrusted markup: the cols, rows, border and frameborder attributes and the frameset's children, through the list parser and
/// layout; then the lists are changed, a frame is inserted first and the viewport resized. Every frame rectangle must be finite and not negative, and the changed page
/// must give the rectangles a fresh page of the same document gives.
/// </summary>
internal static class FramesetTarget
{
    // Lines: an optional "~n" (that many framesets around the first, kept small so a run stays fast), cols, rows, border, frameborder, the cols and rows set afterwards,
    // then the markup of the children.
    public static void Run(ReadOnlySpan<byte> input)
    {
        string[] lines = Encoding.UTF8.GetString(input).Split('\n');
        int first = 0, depth = 0;
        if (lines.Length > 1 && lines[0].StartsWith('~') && int.TryParse(lines[0].AsSpan(1), out depth))
        {
            first = 1;
        }

        string Line(int i) => first + i < lines.Length ? lines[first + i] : string.Empty;
        string cols = Line(0), rows = Line(1), border = Line(2), frameborder = Line(3), newCols = Line(4), newRows = Line(5);
        string children = first + 6 < lines.Length ? string.Join('\n', lines[(first + 6)..]) : "<frame><frame>";

        var html = new StringBuilder("<!DOCTYPE html>");
        for (int i = 0; i < Math.Clamp(depth, 0, 64); i++)
        {
            html.Append("<frameset cols='*,*'>");
        }

        html.Append("<frameset cols='").Append(Attribute(cols)).Append("' rows='").Append(Attribute(rows))
            .Append("' border='").Append(Attribute(border)).Append("' frameborder='").Append(Attribute(frameborder)).Append("'>").Append(children);

        MutableDocument changed = MutableDocument.Parse(html.ToString()), copy = MutableDocument.Parse(html.ToString());
        InteractivePage page = InteractivePage.Create(changed, Options(400, 300));
        Read(page, changed);

        Change(changed, newCols, newRows);
        Change(copy, newCols, newRows);
        page.Resize(90, 50);
        List<Rect> after = Read(page, changed);
        List<Rect> fresh = Read(InteractivePage.Create(copy, Options(90, 50)), copy);
        if (after.Count != fresh.Count)
        {
            throw new InvalidOperationException("incremental frame count differs");
        }

        for (int i = 0; i < after.Count; i++)
        {
            if (after[i].X != fresh[i].X || after[i].Y != fresh[i].Y || after[i].Width != fresh[i].Width || after[i].Height != fresh[i].Height)
            {
                throw new InvalidOperationException($"incremental frame {i} differs: {after[i]} and {fresh[i]}");
            }
        }
    }

    private static HtmlPageOptions Options(double width, double height) =>
        new(FontProviders.ForCurrentThread()) { ViewportWidth = width, ViewportHeight = height };

    private static string Attribute(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("'", "&#39;", StringComparison.Ordinal);

    private static void Change(MutableDocument document, string cols, string rows)
    {
        foreach (MutableNode e in Framesets(document))
        {
            if (e.LocalName == "frameset")
            {
                e.SetAttribute("cols", cols);
                e.SetAttribute("rows", rows);
                e.InsertBefore(document.CreateElement("frame"), e.FirstChild);
                return;
            }
        }
    }

    private static List<MutableNode> Framesets(MutableDocument document)
    {
        var found = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(document.DocumentElement);
        while (stack.Count > 0 && found.Count < 512)
        {
            MutableNode e = stack.Pop();
            if (e.LocalName is "frameset" or "frame")
            {
                found.Add(e);
            }

            for (MutableNode c = e.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                if (c.Kind == NodeKind.Element)
                {
                    stack.Push(c);
                }
            }
        }

        return found;
    }

    private static List<Rect> Read(InteractivePage page, MutableDocument document)
    {
        var rects = new List<Rect>();
        foreach (MutableNode e in Framesets(document))
        {
            Rect r = page.Layout.GetBoundingClientRect(e);
            if (!double.IsFinite(r.X) || !double.IsFinite(r.Y) || !double.IsFinite(r.Width) || !double.IsFinite(r.Height) || r.Width < 0 || r.Height < 0)
            {
                throw new InvalidOperationException($"frame rectangle {r}");
            }

            rects.Add(r);
        }

        return rects;
    }
}
