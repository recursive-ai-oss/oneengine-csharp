using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Dom;

// HTML "content patching": a template with a for attribute is not inserted; what it holds is parsed into the range that the processing
// instructions <?marker name=n>, or <?start name=n> and <?end>, mark in the tree before it, replacing what the range held.
internal sealed partial class TreeBuilder
{
    // By template: the insertion target, start marker and end marker (-1: the range runs to the end of the target).
    private Dictionary<int, (int Target, int Start, int End)>? _patches;

    /// <summary>
    /// The template start tag's "has a for attribute" steps. True when the template is on the stack of open elements and is not to be
    /// inserted; false when it is an ordinary template.
    /// </summary>
    private bool TryPreparePatch(ref Tok t)
    {
        if (t.NoAttrs || !_tz.Attributes.TryGet("for", out AttributeView forAttribute) || forAttribute.Value.IsEmpty)
        {
            return false;
        }

        // A patch that asks to be sanitized (a proposal; nothing here sanitizes) is left in its template, where nothing in it runs.
        if (_tz.Attributes.TryGet("sanitize", out AttributeView sanitize) && !Quirks.AsciiEquals(sanitize.Value, "unsafe"))
        {
            return false;
        }

        string markerName = forAttribute.Value.ToString();
        if (_doc is not null)
        {
            FlushText();
        }

        // The appropriate place for inserting a node, with the insertion target redirection: the scope the markers are looked for in.
        Place(-1, out int scope, out _, out _);
        if (IsHtmlNamed(scope, N.Body) && (_a.Flags[scope] & F.InStack) != 0 && ParentOf(scope) is >= 0 and int html)
        {
            scope = html; // so that a template in body can patch head
        }

        (int start, int end) = FindMarkers(scope, markerName);
        if (start < 0)
        {
            return false;
        }

        int target = ParentOf(start);
        if (target < 0 || (_a.Ns[target] == MathMl && IsIntegrationTarget(target)))
        {
            return false;
        }

        if (start != end)
        {
            var removed = new List<int>();
            for (int node = NextSiblingOf(start); node >= 0 && node != end; node = NextSiblingOf(node))
            {
                removed.Add(node);
            }

            foreach (int node in removed)
            {
                // A removal can run script (a frame's pagehide), which may have taken a later node out already.
                if (ParentOf(node) >= 0)
                {
                    LinkDetach(node);
                }
            }
        }

        int template = CreateElement(ref t, Html, t.Name, Adjust.None);
        (_patches ??= [])[template] = (target, start, end);
        Push(template);
        return true;
    }

    private bool IsIntegrationTarget(int node) => _names.NameOf(_a.Name[node]) is "annotation-xml" or "mi" or "mo" or "mn" or "ms" or "mtext";

    // The "insertion target" part of the appropriate place for inserting a node inside a patching template.
    private bool TryRedirectToPatch(int template, out int parent, out int before)
    {
        parent = before = -1;
        if (_patches is null || !_patches.TryGetValue(template, out (int Target, int Start, int End) patch))
        {
            return false;
        }

        parent = patch.Target;
        // An end marker that has been removed or moved away no longer bounds the range: nodes are appended.
        before = patch.End >= 0 && ParentOf(patch.End) == patch.Target ? patch.End : -1;
        return true;
    }

    // The template end tag: the markers of the patch it closes go.
    private void EndPatch()
    {
        if (_patches is null)
        {
            return;
        }

        for (int i = _sp - 1; i >= 0; i--)
        {
            if (!IsHtmlNamed(_stack[i], N.Template))
            {
                continue;
            }

            if (_patches.Remove(_stack[i], out (int Target, int Start, int End) patch))
            {
                if (_doc is not null)
                {
                    FlushText();
                }

                if (ParentOf(patch.Start) >= 0)
                {
                    LinkDetach(patch.Start);
                }

                if (patch.End >= 0 && patch.End != patch.Start && ParentOf(patch.End) >= 0)
                {
                    LinkDetach(patch.End);
                }
            }

            return;
        }
    }

    private int NextSiblingOf(int id)
    {
        if (_doc is null)
        {
            return _a.Next[id];
        }

        MutableDocument doc = DocOf(id);
        int next = doc.ParserNext(RealOf(id));
        return next < 0 ? -1 : IdOfSlot(doc, next);
    }

    // HTML "find markers" among the scope's descendants. In a working document the walk is over its own slots, so that only the nodes
    // found get a parser handle.
    private (int Start, int End) FindMarkers(int scope, string name)
    {
        MutableDocument? doc = _doc is null ? null : DocOf(scope);
        int root = doc is null ? scope : RealOf(scope);
        for (int node = First(root); node >= 0;)
        {
            if (Kind(node) == NodeKind.ProcessingInstruction && PseudoAttributes.Get(Data(node), "name") == name)
            {
                string target = Target(node);
                if (target == "marker")
                {
                    int marker = Id(node);
                    return (marker, marker);
                }

                if (target == "start")
                {
                    int nesting = 0;
                    for (int sibling = Next(node); sibling >= 0; sibling = Next(sibling))
                    {
                        if (Kind(sibling) != NodeKind.ProcessingInstruction)
                        {
                            continue;
                        }

                        string other = Target(sibling);
                        if (other == "start")
                        {
                            nesting++;
                        }
                        else if (other == "end")
                        {
                            if (nesting == 0)
                            {
                                return (Id(node), Id(sibling));
                            }

                            nesting--;
                        }
                    }

                    return (Id(node), -1);
                }
            }

            _ct.ThrowIfCancellationRequested();
            if (First(node) is >= 0 and int child)
            {
                node = child;
                continue;
            }

            while (node != root && Next(node) < 0)
            {
                node = Parent(node);
            }

            node = node == root ? -1 : Next(node);
        }

        return (-1, -1);

        int First(int n) => doc is null ? _a.First[n] : doc.ParserFirst(n);
        int Next(int n) => doc is null ? _a.Next[n] : doc.ParserNext(n);
        int Parent(int n) => doc is null ? _a.Parent[n] : doc.ParserParent(n);
        NodeKind Kind(int n) => doc is null ? (NodeKind)_a.Kind[n] : doc.ParserKind(n);
        string Target(int n) => doc is null ? _names.NameOf(_a.Name[n]) : doc.ParserNames.NameOf(doc.ParserName(n));
        int Id(int n) => doc is null ? n : IdOfSlot(doc, n);
        string Data(int n) => doc is null
            ? new string((_a.Flags[n] & F.DataSide) != 0 ? _a.Side.AsSpan(_a.DataOff[n], _a.DataLen[n]) : Txt.Slice(_a.DataOff[n], _a.DataLen[n]))
            : doc.Make(n).Data;
    }
}
