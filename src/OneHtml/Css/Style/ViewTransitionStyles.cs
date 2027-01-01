using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Which box of a view transition's pseudo-element tree (CSS View Transitions 1 section 3).</summary>
public enum ViewTransitionPart : byte
{
    /// <summary><c>::view-transition</c>, the root of the tree.</summary>
    Root,

    /// <summary><c>::view-transition-group()</c>.</summary>
    Group,

    /// <summary><c>::view-transition-image-pair()</c>.</summary>
    ImagePair,

    /// <summary><c>::view-transition-old()</c>.</summary>
    Old,

    /// <summary><c>::view-transition-new()</c>.</summary>
    New,

    /// <summary><c>::view-transition-group-children()</c> (CSS View Transitions 2), which holds the groups nested in one.</summary>
    GroupChildren,
}

/// <summary>One pseudo-element of a view transition of the document element, as its selectors see it.</summary>
/// <param name="Part">The box.</param>
/// <param name="Name">The view transition name; ignored for <see cref="ViewTransitionPart.Root"/>.</param>
/// <param name="Classes">The <c>view-transition-class</c> names of the captured element; null for none.</param>
/// <param name="OnlyChild">Whether the pseudo-element has no sibling in the tree, which <c>:only-child</c> asks.</param>
public sealed record ViewTransitionPseudoElement(ViewTransitionPart Part, string? Name = null, IReadOnlyList<string>? Classes = null, bool OnlyChild = false)
{
    internal string IndexName => Part switch
    {
        ViewTransitionPart.Root => "view-transition",
        ViewTransitionPart.Group => "view-transition-group",
        ViewTransitionPart.ImagePair => "view-transition-image-pair",
        ViewTransitionPart.Old => "view-transition-old",
        ViewTransitionPart.New => "view-transition-new",
        ViewTransitionPart.GroupChildren => "view-transition-group-children",
        _ => throw new ArgumentOutOfRangeException(nameof(Part)),
    };

    // Whether a matched selector's arguments, and :only-child after it, name this pseudo-element (CSS View Transitions 1 section 3.2.1).
    internal bool Selects(ComplexSelector selector)
    {
        bool past = false;
        foreach (Simple s in selector.Compounds[^1].Parts)
        {
            if (s.Kind == SimpleKind.PseudoElement)
            {
                past = true;
                if (s.Strings is { } wanted && !Named(wanted))
                {
                    return false;
                }
            }
            else if (past && !Holds(s))
            {
                return false;
            }
        }

        return true;
    }

    // :only-child after the pseudo-element, and :is(), :where() and :not() over it. The parser admits nothing else there and
    // bounds how deep they nest.
    private bool Holds(Simple s)
    {
        if (s.Kind != SimpleKind.Logical)
        {
            return OnlyChild;
        }

        bool any = false;
        foreach (ComplexSelector item in s.Sub?.Items ?? [])
        {
            // Selectors 4 §3.8: a forgiven item is kept for serialization only. It has no compounds and matches nothing.
            if (item.Invalid)
            {
                continue;
            }

            bool all = true;
            foreach (Simple part in item.Compounds[^1].Parts)
            {
                all &= Holds(part);
            }

            any |= all;
        }

        return s.Logical == LogicalKind.Not ? !any : any;
    }

    private bool Named(string[] wanted)
    {
        if (wanted[0].Length != 0 && !string.Equals(wanted[0], Name, StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 1; i < wanted.Length; i++)
        {
            bool found = false;
            foreach (string c in Classes ?? [])
            {
                found |= string.Equals(c, wanted[i], StringComparison.Ordinal);
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }
}

public sealed partial class DocumentStyles
{
    /// <summary>
    /// The computed style of a pseudo-element of the document element's view transition (CSS View Transitions 1 and 2). The library holds no
    /// transition, so the caller says which pseudo-elements exist and passes the style each inherits from: the document element's for
    /// <c>::view-transition</c>, then the parent pseudo-element's. <paramref name="userAgentDeclarations"/> is a declaration block that applies at
    /// the user-agent origin, below every author rule: the user agent style sheet of the specification and the rules it adds during a transition.
    /// The result is never null and is not cached. Rules in <c>@keyframes</c> are not read here; see <see cref="ResolveKeyframes"/>.
    /// </summary>
    /// <param name="pseudo">The pseudo-element.</param>
    /// <param name="parent">The style it inherits from, computed by this view.</param>
    /// <param name="userAgentDeclarations">Declarations such as <c>display: block; position: absolute</c>; may be empty.</param>
    /// <exception cref="ArgumentException">The document has no document element.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public ComputedStyle GetViewTransitionStyle(ViewTransitionPseudoElement pseudo, ComputedStyle parent, string userAgentDeclarations)
    {
        ArgumentNullException.ThrowIfNull(pseudo);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(userAgentDeclarations);
        return _engine.ComputeViewTransition(StyleEngine.DocumentElementOf(_doc), pseudo, parent, _match, userAgentDeclarations);
    }

    /// <summary>
    /// The computed style of a pseudo-element of the view transition of one element (a scoped view transition, CSS View Transitions 2), which
    /// selectors name through that element: <c>#card::view-transition-group(title)</c>. Otherwise as the overload for the document element.
    /// </summary>
    /// <param name="root">The element whose transition it is, in this view's document.</param>
    /// <param name="pseudo">The pseudo-element.</param>
    /// <param name="parent">The style it inherits from, computed by this view.</param>
    /// <param name="userAgentDeclarations">Declarations that apply at the user-agent origin; may be empty.</param>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not an element of this view's document.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public ComputedStyle GetViewTransitionStyle(Node root, ViewTransitionPseudoElement pseudo, ComputedStyle parent, string userAgentDeclarations)
    {
        ArgumentNullException.ThrowIfNull(pseudo);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(userAgentDeclarations);
        if (root.IsNull || !root.IsElement || root.Document != _doc)
        {
            throw new ArgumentException("The root of a view transition is an element of the document.", nameof(root));
        }

        return _engine.ComputeViewTransition(root, pseudo, parent, _match, userAgentDeclarations);
    }
}
