using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    // Popover key to the popover and its invoker; null until a host first names one.
    private Dictionary<ulong, (MutableNode Popover, MutableNode Invoker)>? _popoverInvokers;

    internal bool KeepsPopoverInvokers => _popoverInvokers is not null;

    /// <summary>
    /// Keeps the invoker of a popover (HTML 6.12: the source it was shown with), which sequential focus navigation places the showing popover
    /// after (HTML 6.6.2). Once a host has called this, even with the null node, popovers are no longer matched to buttons by their
    /// <c>popovertarget</c> attribute: a popover without a kept invoker stays where it is in the tree. Snapshots of this document follow.
    /// </summary>
    /// <param name="popover">An element of this document.</param>
    /// <param name="invoker">The element that showed it, or the null node for none.</param>
    /// <exception cref="DomException">An element is stale or belongs to another document.</exception>
    public void SetPopoverInvoker(MutableNode popover, MutableNode invoker)
    {
        Check(popover);
        if (_popoverInvokers is null)
        {
            _popoverInvokers = [];
            // A document that has made no snapshot yet marks its first one when it makes it.
            if (_latest is not null)
            {
                _latest.Document.Working = _latest;
            }
        }

        if (invoker.IsNull)
        {
            _popoverInvokers.Remove(popover.Key);
        }
        else
        {
            Check(invoker);
            _popoverInvokers[popover.Key] = (popover, invoker);
        }
    }

    // The kept pairs whose popover is showing and whose two elements are in the document; null when no host keeps invokers.
    internal List<(MutableNode Popover, MutableNode Invoker)>? ShowingPopoverInvokers()
    {
        if (_popoverInvokers is null)
        {
            return null;
        }

        var result = new List<(MutableNode, MutableNode)>();
        foreach ((MutableNode popover, MutableNode invoker) in _popoverInvokers.Values)
        {
            if (!popover.IsStale && !invoker.IsStale && popover.IsConnected && invoker.IsConnected && GetFormState(popover, FormStateKind.PopoverOpen) is true)
            {
                result.Add((popover, invoker));
            }
        }

        return result;
    }
}
