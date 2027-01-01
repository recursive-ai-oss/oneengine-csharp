using OneRender.Forms;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// Undo, redo and execCommand for editing hosts (HTML §6.8, UI Events / Input Events Level 2 §5). The history is the host's own: each edit
// keeps the changes it made to the DOM, and undo takes them back node by node, redo makes them again. A page that edits with its own model
// cancels the history* beforeinput event and never reaches this code. Where a script has changed the DOM since, the step still acts on the
// nodes it changed, wherever they are now (observed in Chrome).
public sealed partial class InteractivePage
{
    private const int MaxHostHistory = 100;
    private const int MaxHostHistoryChanges = 20_000;

    private readonly record struct HostSel(DomPoint Anchor, DomPoint Focus);

    // One node put in or taken out, or one value replaced.
    private readonly record struct HostChange(MutationRecordType Type, MutableNode Target, MutableNode Node, MutableNode Next, bool Added,
        string? Name, string? Namespace, string? Old, string? New);

    private sealed class HostHistoryEntry(MutableNode host, string type, HostSel beforeSel, MutationObserver observer)
    {
        public MutableNode Host { get; } = host;

        public string Type { get; } = type;

        public HostSel BeforeSel { get; } = beforeSel;

        public HostSel AfterSel { get; set; }

        public MutationObserver Observer { get; } = observer;

        public List<HostChange> Changes { get; } = [];
    }

    private readonly List<HostHistoryEntry> _undoStack = [];
    private readonly List<HostHistoryEntry> _redoStack = [];
    private HostHistoryEntry? _compEntry;

    private HostSel TakeHostSelection()
    {
        if (_selAnchor.IsNull || _selFocus.IsNull || _snap is null || !_snap.Contains(_snap.ToMutable(_selAnchor)) || !_snap.Contains(_snap.ToMutable(_selFocus)))
        {
            return default;
        }

        return new HostSel(new DomPoint(_snap.ToMutable(_selAnchor), _selAnchorOffset), new DomPoint(_snap.ToMutable(_selFocus), _selFocusOffset));
    }

    // The entry for an edit about to be made at the host, which watches what the edit changes.
    private HostHistoryEntry BeginHostHistory(MutableNode host, string inputType)
    {
        var observer = new MutationObserver(static (_, _) => { });
        observer.Observe(host, new MutationObserverInit { ChildList = true, Subtree = true, AttributeOldValue = true, CharacterDataOldValue = true });
        return new HostHistoryEntry(host, inputType, TakeHostSelection(), observer);
    }

    // Records the edit once the page shows it. Typing in a row at one host is one step, as in browsers.
    private void EndHostHistory(HostHistoryEntry? e)
    {
        if (e is null)
        {
            return;
        }

        IReadOnlyList<MutationRecord> records = e.Observer.TakeRecords();
        e.Observer.Disconnect();
        if (records.Count == 0)
        {
            return;
        }

        if (records.Count > MaxHostHistoryChanges)
        {
            _undoStack.Clear();
            _redoStack.Clear();
            return;
        }

        // A record has the value from before its change; the value after it is what the next one found, or what is there now.
        var later = new Dictionary<(MutableNode, string?, string?), string?>();
        for (int i = records.Count - 1; i >= 0; i--)
        {
            MutationRecord r = records[i];
            if (r.Type == MutationRecordType.ChildList)
            {
                for (int j = r.AddedNodes.Count - 1; j >= 0; j--)
                {
                    e.Changes.Add(new HostChange(r.Type, r.Target, r.AddedNodes[j], j + 1 < r.AddedNodes.Count ? r.AddedNodes[j + 1] : r.NextSibling, true, null, null, null, null));
                }

                for (int j = r.RemovedNodes.Count - 1; j >= 0; j--)
                {
                    e.Changes.Add(new HostChange(r.Type, r.Target, r.RemovedNodes[j], j + 1 < r.RemovedNodes.Count ? r.RemovedNodes[j + 1] : r.NextSibling, false, null, null, null, null));
                }

                continue;
            }

            var key = (r.Target, r.AttributeName, r.AttributeNamespace);
            if (!later.TryGetValue(key, out string? value))
            {
                value = r.Type == MutationRecordType.CharacterData ? r.Target.Data : r.Target.GetAttributeNS(r.AttributeNamespace, r.AttributeName!);
            }

            later[key] = r.OldValue;
            e.Changes.Add(new HostChange(r.Type, r.Target, default, default, false, r.AttributeName, r.AttributeNamespace, r.OldValue, value));
        }

        e.Changes.Reverse();
        e.AfterSel = TakeHostSelection();
        _redoStack.Clear();
        if (_undoStack.Count > 0 && e.Type == "insertText")
        {
            HostHistoryEntry last = _undoStack[^1];
            if (last.Type == "insertText" && last.Host.Equals(e.Host) && last.AfterSel == e.BeforeSel && last.Changes.Count + e.Changes.Count <= MaxHostHistoryChanges)
            {
                last.Changes.AddRange(e.Changes);
                last.AfterSel = e.AfterSel;
                return;
            }
        }

        _undoStack.Add(e);
        if (_undoStack.Count > MaxHostHistory)
        {
            _undoStack.RemoveAt(0);
        }
    }

    // Takes one change back (undo), or makes it again. A node or value that a script has since changed out of reach is left alone.
    private static void Replay(in HostChange c, bool redo)
    {
        if (c.Target.IsStale || (!c.Node.IsNull && c.Node.IsStale))
        {
            return;
        }

        if (c.Type == MutationRecordType.ChildList)
        {
            if (c.Added != redo)
            {
                if (!c.Node.Parent.IsNull)
                {
                    c.Node.Parent.RemoveChild(c.Node);
                }
            }
            else if (!HostDom.IsInclusiveAncestor(c.Node, c.Target))
            {
                c.Target.InsertBefore(c.Node, !c.Next.IsNull && !c.Next.IsStale && c.Next.Parent.Equals(c.Target) ? c.Next : default);
            }

            return;
        }

        string? from = redo ? c.Old : c.New, to = redo ? c.New : c.Old;
        if (c.Type == MutationRecordType.CharacterData)
        {
            // Only the stretch the edit replaced is put back, so that what a script added elsewhere in the text stays.
            from ??= string.Empty;
            to ??= string.Empty;
            int head = 0, tail = 0, most = Math.Min(from.Length, to.Length);
            while (head < most && from[head] == to[head])
            {
                head++;
            }

            while (tail < most - head && from[^(tail + 1)] == to[^(tail + 1)])
            {
                tail++;
            }

            string data = c.Target.Data;
            int length = from.Length - head - tail;
            if (head + length <= data.Length && data.AsSpan(head, length).SequenceEqual(from.AsSpan(head, length)))
            {
                c.Target.ReplaceData(head, length, to.Substring(head, to.Length - head - tail));
            }
        }
        else if (c.Target.GetAttributeNS(c.Namespace, c.Name!) == from)
        {
            if (to is null)
            {
                c.Target.RemoveAttributeNS(c.Namespace, c.Name!);
            }
            else
            {
                c.Target.SetAttributeNS(c.Namespace, c.Name!, to);
            }
        }
    }

    private static bool Within(DomPoint p, MutableNode host) => !p.Node.IsNull && !p.Node.IsStale && HostDom.IsInclusiveAncestor(host, p.Node);

    private static DomPoint Clamped(DomPoint p) => new(p.Node, Math.Clamp(p.Offset, 0, HostDom.Length(p.Node)));

    private static bool HasHostHistory(List<HostHistoryEntry> from, MutableNode host)
    {
        for (int i = from.Count - 1; i >= 0; i--)
        {
            if (!from[i].Host.IsStale && from[i].Host.Equals(host))
            {
                return true;
            }
        }

        return false;
    }

    private InputOutcome HostHistoryStep(bool redo, double time, CancellationToken ct)
    {
        _hostEditDepth++;
        try
        {
            return HostHistoryStepCore(redo, time, ct);
        }
        finally
        {
            _hostEditDepth--;
        }
    }

    private InputOutcome HostHistoryStepCore(bool redo, double time, CancellationToken ct)
    {
        if (!TryHostContext(out HostCtx c))
        {
            return InputOutcome.None;
        }

        _lastTime = Math.Max(_lastTime, time);
        _goalX = double.NaN;
        string type = redo ? "historyRedo" : "historyUndo";
        // Asked only when the host has a step to undo or redo, as browsers do: with an empty history nothing is fired and no edit follows.
        if (!HasHostHistory(redo ? _redoStack : _undoStack, c.Host))
        {
            return InputOutcome.None;
        }

        // The range is the selection the step will act around (Input Events 2 leaves it to the user agent; browsers report the selection).
        StaticRange[]? ranges = c.Start.Node.IsNull || c.End.Node.IsNull ? null : new StaticRange[] { new(new BoundaryPoint(c.Start.Node, c.Start.Offset), new BoundaryPoint(c.End.Node, c.End.Offset)) };
        if (!FireHostInput("beforeinput", true, type, null, false, c.HostNode, time, ranges))
        {
            return InputOutcome.DefaultPrevented | FlushStates(ct);
        }

        if (!TryHostContext(out c))
        {
            return Flush(ct);
        }

        List<HostHistoryEntry> from = redo ? _redoStack : _undoStack, to = redo ? _undoStack : _redoStack;
        int at = -1;
        for (int i = from.Count - 1; i >= 0; i--)
        {
            if (from[i].Host.IsStale)
            {
                from.RemoveAt(i);
                continue;
            }

            if (from[i].Host.Equals(c.Host))
            {
                at = i;
                break;
            }
        }

        if (at < 0)
        {
            return InputOutcome.None;
        }

        HostHistoryEntry e = from[at];
        from.RemoveAt(at);
        to.Add(e);
        MutableNode host = c.Host;
        for (int i = 0; i < e.Changes.Count; i++)
        {
            HostChange change = e.Changes[redo ? i : e.Changes.Count - 1 - i];
            Replay(in change, redo);
        }

        HostSel sel = redo ? e.AfterSel : e.BeforeSel;
        _hostActivity = time;
        InputOutcome outcome = InputOutcome.EditChanged | Flush(ct);
        if (Within(sel.Anchor, host) && Within(sel.Focus, host))
        {
            DomPoint a = Clamped(sel.Anchor), f = Clamped(sel.Focus);
            SetBaseAndExtent(a.Node, a.Offset, f.Node, f.Offset);
        }
        else
        {
            CollapseSelection(host, 0);
        }

        if (TryNodeOf(host, out Node hostNode) && !hostNode.IsNull)
        {
            FireHostInput("input", false, type, null, false, hostNode, time);
        }

        RefreshHostView(time, restart: true);
        return outcome | InputOutcome.Relaid | RevealHostCaret() | FlushStates(ct);
    }

    /// <summary>
    /// <c>document.execCommand</c> for the commands editors still call (UI Events execCommand draft): <c>insertText</c> (with
    /// <paramref name="value"/>, where a line feed makes a paragraph), <c>insertHTML</c>, <c>insertImage</c> (with the address as <paramref name="value"/>), <c>defaultParagraphSeparator</c> (<c>div</c> or <c>p</c>, anywhere on the page), <c>delete</c>, <c>forwardDelete</c>, <c>insertParagraph</c>, <c>insertLineBreak</c>, <c>selectAll</c>,
    /// <c>undo</c>, <c>redo</c>, <c>styleWithCSS</c>, the inline formatting commands <c>bold</c>, <c>italic</c>, <c>underline</c>, <c>strikeThrough</c>, <c>superscript</c>, <c>subscript</c>, <c>foreColor</c>, <c>backColor</c>, <c>hiliteColor</c>, <c>fontName</c>, <c>fontSize</c>, <c>createLink</c>, <c>unlink</c> and <c>removeFormat</c>, and the block commands <c>justifyLeft</c>, <c>justifyRight</c>, <c>justifyCenter</c>, <c>justifyFull</c>, <c>indent</c>, <c>outdent</c>, <c>insertOrderedList</c>, <c>insertUnorderedList</c>, <c>formatBlock</c> and <c>insertHorizontalRule</c>. Command names compare without regard to case. Editing commands act on the selection of the editing host
    /// the selection is in and run the same <c>beforeinput</c> and <c>input</c> sequence as the keys.
    /// </summary>
    /// <param name="commandId">The command name.</param>
    /// <param name="value">The argument: the text, markup, address or element name of the commands above that take one. Null is the empty string.</param>
    /// <param name="outcome">What changed on the page, as for a key.</param>
    /// <param name="cancellationToken">Cancels the relayout.</param>
    /// <remarks>A formatting or block command does nothing in a host of more than 10,000 nodes or 200 levels.</remarks>
    /// <returns>False when the command is not supported, the selection is not in an editing host (except <c>selectAll</c>), a listener canceled <c>beforeinput</c>, or the command had nothing to do; true when it ran.</returns>
    public bool ExecCommand(string commandId, string? value, out InputOutcome outcome, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commandId);
        // A command run by a listener of another command's events does nothing.
        if (_scriptCommand > 0)
        {
            outcome = InputOutcome.None;
            return false;
        }

        _scriptCommand++;
        try
        {
            return ExecCommandCore(commandId, value, out outcome, cancellationToken);
        }
        finally
        {
            _scriptCommand--;
        }
    }

    private bool ExecCommandCore(string commandId, string? value, out InputOutcome outcome, CancellationToken cancellationToken)
    {
        double t = _lastTime;
        outcome = InputOutcome.None;
        if (commandId.Equals("selectAll", StringComparison.OrdinalIgnoreCase))
        {
            if (TryHostContext(out HostCtx c))
            {
                outcome = SelectAllInHost(c);
                return true;
            }

            if (_mutable is null)
            {
                return false;
            }

            FlushPending();
            outcome = SelectAllChildren(_page.Document.DocumentElement) ? InputOutcome.EditChanged : InputOutcome.None;
            return outcome != InputOutcome.None;
        }

        if (commandId.Equals("defaultParagraphSeparator", StringComparison.OrdinalIgnoreCase))
        {
            return SetParagraphSeparator(value);
        }

        if (commandId.Equals("insertText", StringComparison.OrdinalIgnoreCase))
        {
            // A focused text control is what the command is about, also where it is marked as an editing host.
            outcome = string.IsNullOrEmpty(value) ? InputOutcome.None
                : Active() is not null ? RunEdit(s => s.Insert(_editHost!, value, "insertText", value, TextEditor.EditKind.Typing, t), t, cancellationToken)
                : HostInsertCommandText(value, t, cancellationToken);
        }
        else if (commandId.Equals("insertHTML", StringComparison.OrdinalIgnoreCase))
        {
            // A text control holds text only: it takes the text of the markup, as in the reference browser.
            string plain = Active() is null || string.IsNullOrEmpty(value) ? string.Empty : MutableDocument.Parse("<body>" + value).DocumentElement.TextContent;
            outcome = Active() is null ? HostInsertHtml(value ?? string.Empty, t, cancellationToken)
                : plain.Length == 0 ? InputOutcome.None
                : RunEdit(s => s.Insert(_editHost!, plain, "insertText", plain, TextEditor.EditKind.Typing, t), t, cancellationToken);
        }
        else if (commandId.Equals("insertImage", StringComparison.OrdinalIgnoreCase))
        {
            outcome = string.IsNullOrEmpty(value) ? InputOutcome.None : HostInsertImage(value, t, cancellationToken);
        }
        else if (commandId.Equals("delete", StringComparison.OrdinalIgnoreCase) || commandId.Equals("forwardDelete", StringComparison.OrdinalIgnoreCase))
        {
            // The command runs, as browsers report it, also where nothing lies in its direction.
            bool host = TryHostContext(out _);
            outcome = HostDelete(commandId.Length > "delete".Length, false, t, cancellationToken);
            return host && (outcome & InputOutcome.DefaultPrevented) == 0;
        }
        else if (commandId.Equals("insertParagraph", StringComparison.OrdinalIgnoreCase))
        {
            outcome = HostInsertParagraph(t, cancellationToken);
        }
        else if (commandId.Equals("insertLineBreak", StringComparison.OrdinalIgnoreCase))
        {
            outcome = HostInsertLineBreak(t, cancellationToken);
        }
        else if (commandId.Equals("styleWithCSS", StringComparison.OrdinalIgnoreCase))
        {
            _editing.StyleWithCss = !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
            return true;
        }
        else if (commandId.ToLowerInvariant() is { } command && (EditingCommands.IsInlineCommand(command) || EditingCommands.IsBlockCommand(command)))
        {
            outcome = HostCommand(command, value ?? string.Empty, t, out bool ran, cancellationToken);
            return ran && (outcome & InputOutcome.DefaultPrevented) == 0;
        }
        else if (commandId.Equals("undo", StringComparison.OrdinalIgnoreCase))
        {
            outcome = HostHistoryStep(false, t, cancellationToken);
        }
        else if (commandId.Equals("redo", StringComparison.OrdinalIgnoreCase))
        {
            outcome = HostHistoryStep(true, t, cancellationToken);
        }

        return outcome != InputOutcome.None && (outcome & InputOutcome.DefaultPrevented) == 0;
    }

    /// <summary><see cref="ExecCommand(string, string?, out InputOutcome, CancellationToken)"/> without the outcome, for a caller that repaints every frame.</summary>
    /// <param name="commandId">The command name.</param>
    /// <param name="value">The argument of <c>insertText</c>.</param>
    /// <returns>Whether the command ran.</returns>
    public bool ExecCommand(string commandId, string? value = null) => ExecCommand(commandId, value, out _);

    // Scrolls the containers of the host (and the viewport) the least that shows the caret line.
    private InputOutcome RevealHostCaret()
    {
        if (!TryHostContext(out HostCtx c) || !TryCaretViewportRect(HostDom.Canonical(c.Focus), out Rect r))
        {
            return InputOutcome.None;
        }

        return ScrollIntoViewCore(c.HostNode, new Rect(r.X, r.Y, Math.Max(r.Width, 1), Math.Max(r.Height, 1)));
    }
}
