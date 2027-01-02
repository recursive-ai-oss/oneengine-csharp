using OneRender.Painting;

namespace OneRender.Interaction;

/// <summary>
/// The old state of a cross-document view transition (CSS View Transitions 2 section 12.5): the pictures and boxes of the named elements
/// of a page as <see cref="InteractivePage.CaptureOutboundViewTransition"/> took them. It holds no reference to that page or to its
/// images, which it remembers by address, and can be given to the next document's <see cref="InteractivePage.StartInboundViewTransition"/>.
/// Whether a navigation may carry it is the host's to decide (same origin, no redirect across origins, both documents opted in).
/// </summary>
public sealed class ViewTransitionSnapshot
{
    // The pictures of one snapshot may not take more than about this.
    internal const long MaxBytes = 16 * 1024 * 1024;

    internal ViewTransitionSnapshot(IReadOnlyList<string> types, (double Width, double Height) viewport, List<ViewTransitionGroup> groups,
        Dictionary<int, (string Address, bool Stored, ImageRequestKind Kind)> images)
    {
        Types = types;
        Viewport = viewport;
        Groups = groups;
        Images = images;
    }

    /// <summary>The types the old document's transition had when it was taken; the new document's are its own.</summary>
    public IReadOnlyList<string> Types { get; }

    internal (double Width, double Height) Viewport { get; }

    // Never changed once made: an inbound transition copies what it uses.
    internal List<ViewTransitionGroup> Groups { get; }

    // The handles of the old page's image source that the pictures draw, and the address each was asked for by.
    internal Dictionary<int, (string Address, bool Stored, ImageRequestKind Kind)> Images { get; }
}

/// <summary>Why the old state of a cross-document view transition was not taken.</summary>
public enum ViewTransitionCaptureFailure
{
    /// <summary>It was taken.</summary>
    None,

    /// <summary>The page has no document element to take.</summary>
    NoDocumentElement,

    /// <summary>Two rendered elements have the same <c>view-transition-name</c>.</summary>
    DuplicateName,

    /// <summary>More than 1,024 elements have a name.</summary>
    TooManyNames,

    /// <summary>The pictures pass 16 MiB, or a limit of a display list.</summary>
    TooLarge,
}

/// <summary>What <see cref="InteractivePage.CaptureOutboundViewTransition"/> made.</summary>
/// <param name="Snapshot">The old state, or null when it was not taken; the navigation then goes on without a transition.</param>
/// <param name="Failure">Why there is no snapshot; <see cref="ViewTransitionCaptureFailure.None"/> when there is one.</param>
public readonly record struct ViewTransitionCaptureResult(ViewTransitionSnapshot? Snapshot, ViewTransitionCaptureFailure Failure);
