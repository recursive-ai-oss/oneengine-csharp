using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneEngine;

// The states only a host knows: which scroll targets are current, which scroll buttons are disabled, what the parts of its
// scrollbars are doing and the env() values. Each replaces what the context said, without setting the context again.
public sealed partial class CascadeStyleEngine
{
    private HashSet<NodeId>? _targets;
    private List<(NodeId Node, PseudoElementKind Kind)>? _buttons;
    private List<(NodeId Node, PseudoElementKind Kind, ScrollPartStates States)>? _parts;
    private EnvironmentValues? _environment;

    // Whether one of them changed since the last update, and the elements whose scroll buttons or parts it was about.
    private bool _hostChanged;
    private bool _hostReachesStyles;
    private readonly HashSet<NodeId> _hostElements = [];

    /// <summary>Gives the elements that match <c>:target-current</c>.</summary>
    internal void SetTargetCurrentSet(IReadOnlyList<int> slots)
    {
        var now = new HashSet<NodeId>(slots.Count);
        foreach (int slot in slots)
        {
            now.Add(Store.IdOf(slot));
        }

        if (_targets is null ? now.Count == 0 : _targets.SetEquals(now))
        {
            return;
        }

        _targets = now;
        _hostChanged = _hostReachesStyles = true;
    }

    /// <summary>Gives the disabled scroll buttons, by originating element.</summary>
    internal void SetDisabledScrollButtons(IReadOnlyList<(int Slot, PseudoElementKind Kind)> buttons)
    {
        var now = buttons.Select(b => (Node: Store.IdOf(b.Slot), b.Kind)).ToList();
        if (_buttons is null ? now.Count == 0 : _buttons.ToHashSet().SetEquals(now))
        {
            return;
        }

        NoteHostElements(_buttons?.Select(b => b.Node));
        NoteHostElements(now.Select(b => b.Node));
        _buttons = now;
    }

    /// <summary>Gives the states of the parts of the scrollbars, by originating element.</summary>
    internal void SetScrollPartStates(IReadOnlyList<(int Slot, PseudoElementKind Kind, ScrollPartStates States)> parts)
    {
        var now = parts.Select(p => (Node: Store.IdOf(p.Slot), p.Kind, p.States)).ToList();
        if (_parts is null ? now.Count == 0 : _parts.ToHashSet().SetEquals(now))
        {
            return;
        }

        NoteHostElements(_parts?.Select(p => p.Node));
        NoteHostElements(now.Select(p => p.Node));
        _parts = now;
    }

    /// <summary>Gives the values of <c>env()</c>.</summary>
    internal void SetEnvironmentValues(EnvironmentValues environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.Equals(_environment ?? _context.Environment))
        {
            return;
        }

        _environment = environment;
        _hostChanged = _hostReachesStyles = true;
    }

    private void NoteHostElements(IEnumerable<NodeId>? nodes)
    {
        _hostElements.UnionWith(nodes ?? []);
        _hostChanged = true;
    }

    private StyleContext WithHostStates(StyleContext context)
    {
        if (_targets is not null)
        {
            context = context.WithTargetCurrentSet(_targets.Select(Held).Where(n => !n.IsNull).ToList());
        }

        if (_buttons is not null)
        {
            context = context.WithDisabledScrollButtons(_buttons.Select(b => (Element: Held(b.Node), b.Kind)).Where(b => !b.Element.IsNull).ToList());
        }

        if (_parts is not null)
        {
            context = context.WithScrollPartStates(_parts.Select(p => (Element: Held(p.Node), p.Kind, p.States)).Where(p => !p.Element.IsNull).ToList());
        }

        return _environment is null ? context : context with { Environment = _environment };
    }

    // Buttons and parts style pseudo-elements only, so their elements are looked at again. A target or env() change that did
    // not restyle in place may reach anywhere.
    private void QueueHostStates()
    {
        if (_live is null)
        {
            _all |= _hostReachesStyles;
        }

        foreach (NodeId id in _hostElements)
        {
            if (!Held(id).IsNull)
            {
                Queue(id.Slot);
            }
        }
    }

    private void ForgetHostChanges()
    {
        _hostChanged = _hostReachesStyles = false;
        _hostElements.Clear();
    }
}
