using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

// CSS View Transitions 2 section 12.5: a transition whose old state is taken in one document and whose new state in the next.
public sealed partial class InteractivePage
{
    /// <summary>
    /// Takes the old state of a cross-document view transition, when the page is about to be left (CSS View Transitions 2 section 12.5.1).
    /// Every running transition of the page is skipped, the page is brought up to date with <c>:active-view-transition-type()</c> matching
    /// <paramref name="types"/>, and the named elements are captured. The page is otherwise as before when this returns.
    /// </summary>
    /// <param name="types">The types of the outbound transition, from the page's <c>@view-transition</c> rule and its <c>pageswap</c> listeners; null for none.</param>
    /// <param name="cancellationToken">Stops the capture.</param>
    /// <returns>The snapshot, or why there is none.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled: nothing is captured; the page's running
    /// transitions have been skipped all the same, and no transition is left active.</exception>
    public ViewTransitionCaptureResult CaptureOutboundViewTransition(IReadOnlyList<string>? types = null, CancellationToken cancellationToken = default)
    {
        foreach (ActiveTransition scoped in _scoped.ToArray())
        {
            SkipViewTransition(scoped.Transition, ViewTransitionError.Skipped);
        }

        if (_transition is { } running)
        {
            SkipViewTransition(running.Transition, ViewTransitionError.Skipped);
        }

        var outbound = new ActiveTransition(new ViewTransition(this, types), default);
        _transition = outbound;
        try
        {
            ApplyViewTransitionContext();
            Flush(cancellationToken);
            if (ViewTransitionOverlay.DocumentElement(CurrentStyleSource().Document).IsNull)
            {
                return new(null, ViewTransitionCaptureFailure.NoDocumentElement);
            }

            if (CollectNamedElements(outbound, cancellationToken) is not { } named)
            {
                return new(null, outbound.Failure);
            }

            var images = _options.Images is { } source ? new RecordingImageSource(source) : null;
            PaintOptions options = CaptureOptions() with { Images = images };
            long bytes = 0;
            try
            {
                if (!TakeOldState(outbound, named, in options, ref bytes, cancellationToken))
                {
                    return new(null, ViewTransitionCaptureFailure.TooLarge);
                }
            }
            catch (DisplayListLimitException)
            {
                return new(null, ViewTransitionCaptureFailure.TooLarge);
            }

            var drawn = new Dictionary<int, (string, bool, ImageRequestKind)>();
            if (images is not null)
            {
                HashSet<string> chosen = ChosenSources(_options.Images!);
                foreach ((int handle, (string address, bool stored, ImageRequestKind kind)) in images.Asked)
                {
                    // A relative address means something else in the next document. A source the host chose is its own name for a picture.
                    string lasting = chosen.Contains(address) ? address : ResourceAddress.Resolve(_page.Styled.DocumentBaseUrl ?? _options.BaseUrl, address);
                    bytes += lasting.Length * 2L;
                    drawn[handle] = (lasting, stored, kind);
                }
            }

            return bytes > ViewTransitionSnapshot.MaxBytes
                ? new(null, ViewTransitionCaptureFailure.TooLarge)
                : new(new ViewTransitionSnapshot([.. outbound.Transition.Types], (_options.ViewportWidth, _options.ViewportHeight), outbound.Groups, drawn), ViewTransitionCaptureFailure.None);
        }
        finally
        {
            _transition = null;
            ApplyViewTransitionContext();
        }
    }

    /// <summary>
    /// Starts the new document's side of a cross-document view transition (CSS View Transitions 2 section 12.5.2), at its first rendering
    /// opportunity, before <c>pagereveal</c>. There is no update callback: the transition is in
    /// <see cref="ViewTransitionPhase.UpdateCallbackCalled"/>, its <c>updateCallbackDone</c> is resolved, and the host calls
    /// <see cref="ViewTransition.UpdateCallbackSettled"/> with true once <c>pagereveal</c> has been dispatched, which takes the new state.
    /// It is skipped with <see cref="ViewTransitionError.InvalidState"/> when the viewport is not the size it was for the snapshot, and
    /// with <see cref="ViewTransitionError.Skipped"/> when the document has started a transition of its own, which goes on.
    /// The events say what happens, as for <see cref="StartViewTransition(IReadOnlyList{string})"/>, except that no update callback is asked for.
    /// </summary>
    /// <param name="snapshot">The old state, taken by the document before; it is not changed.</param>
    /// <param name="types">The types from this document's <c>@view-transition</c> rule; null for none.</param>
    public ViewTransition StartInboundViewTransition(ViewTransitionSnapshot snapshot, IReadOnlyList<string>? types = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var transition = new ViewTransition(this, types) { Phase = ViewTransitionPhase.UpdateCallbackCalled };
        var active = new ActiveTransition(transition, default) { Inbound = snapshot, Viewport = snapshot.Viewport };
        if (_transition is not null)
        {
            transition.Phase = ViewTransitionPhase.Done;
            transition.Error = ViewTransitionError.Skipped;
            _transitionEvents.Enqueue(new(transition, ViewTransitionEventKind.ReadyRejected, ViewTransitionError.Skipped));
            _transitionEvents.Enqueue(new(transition, ViewTransitionEventKind.Finished));
            return transition;
        }

        _transition = active;
        ApplyViewTransitionContext();
        if (snapshot.Viewport != (_options.ViewportWidth, _options.ViewportHeight))
        {
            SkipViewTransition(transition, ViewTransitionError.InvalidState);
        }

        return transition;
    }

    // The pictures of the named elements, in paint order. False once they pass the bound of a snapshot.
    private bool TakeOldState(ActiveTransition active, List<Captured> named, in PaintOptions options, ref long bytes, CancellationToken cancellationToken)
    {
        var others = new HashSet<int>();
        foreach (Captured c in named)
        {
            if (!c.Root)
            {
                others.Add(c.Styled);
            }
        }

        foreach (Captured c in named)
        {
            ViewTransitionGroup g = c.Group;
            g.Old = new Picture();
            Take(active, c, g.Old, others, in options, cancellationToken);
            bytes += g.Old.List.ApproximateBytes;
            if (bytes > ViewTransitionSnapshot.MaxBytes)
            {
                return false;
            }

            g.OldGeometry = GeometryOf(active, c, g.Old);
            if (g.OldGeometry.IsDegenerate || Collapsed(c))
            {
                g.Old.List.Clear();
            }

            g.OldContainer = c.Container;
            active.Groups.Add(g);
        }

        return true;
    }

    // Copies the old state of another document into an inbound transition, its images looked up again in this page's image source.
    private void BringInbound(ActiveTransition active)
    {
        if (active.Inbound is not { } snapshot)
        {
            return;
        }

        active.Inbound = null;
        var handles = new Dictionary<int, int>();
        var missing = new List<string>();
        foreach ((int old, (string address, bool stored, ImageRequestKind kind)) in snapshot.Images)
        {
            if (_options.Images is { } images && images.TryGetImage(address, stored, kind, out ImageInfo info))
            {
                handles[old] = info.Handle.Value;
            }
            else
            {
                missing.Add(address);
            }
        }

        bool unnamed = false;
        foreach (ViewTransitionGroup taken in snapshot.Groups)
        {
            Picture old = taken.Old!;
            for (int i = 0; i < old.List.Count; i++)
            {
                DisplayItem item = old.List[i];
                unnamed |= item.Kind == ItemKind.Image && !snapshot.Images.ContainsKey(item.Image.Value);
            }

            var picture = new Picture { Box = old.Box, Bounded = old.Bounded };
            picture.List.Append(old.List, 0, handles);
            active.Groups.Add(new ViewTransitionGroup(taken.Name)
            {
                Classes = taken.Classes,
                Old = picture,
                OldGeometry = taken.OldGeometry,
                OldContainer = taken.OldContainer,
            });
        }

        // Canvases, video frames and the pictures of nested documents have no address to find them by.
        if (unnamed)
        {
            missing.Add(string.Empty);
        }

        missing.Sort(StringComparer.Ordinal);
        active.Transition.Unresolved = missing;
    }

    private HashSet<string> ChosenSources(IImageSource images)
    {
        var chosen = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<Node>();
        stack.Push(ViewTransitionOverlay.DocumentElement(CurrentStyleSource().Document));
        while (stack.TryPop(out Node element))
        {
            if (element.IsNull)
            {
                continue;
            }

            if (element.LocalName == "img" && images.TryGetElementSource(element, out string address))
            {
                chosen.Add(address);
            }

            for (Node child = element.LastChild; !child.IsNull; child = child.PreviousSibling)
            {
                if (child.IsElement)
                {
                    stack.Push(child);
                }
            }

            if (element.ShadowRoot is { IsNull: false } shadow)
            {
                for (Node child = shadow.LastChild; !child.IsNull; child = child.PreviousSibling)
                {
                    if (child.IsElement)
                    {
                        stack.Push(child);
                    }
                }
            }
        }

        return chosen;
    }

    // Remembers which address each handle of a painted picture was asked for by.
    private sealed class RecordingImageSource(IImageSource inner) : IImageSource
    {
        public readonly Dictionary<int, (string Address, bool Stored, ImageRequestKind Kind)> Asked = [];

        public bool TryGetImage(string address, out ImageInfo image)
        {
            bool found = inner.TryGetImage(address, out image);
            Note(found, address, false, image);
            return found;
        }

        public bool TryGetImage(string address, bool storedOrientation, out ImageInfo image)
        {
            bool found = inner.TryGetImage(address, storedOrientation, out image);
            Note(found, address, storedOrientation, image);
            return found;
        }

        public bool TryGetImage(string address, bool storedOrientation, ImageRequestKind kind, out ImageInfo image)
        {
            bool found = inner.TryGetImage(address, storedOrientation, kind, out image);
            Note(found, address, storedOrientation, image, kind);
            return found;
        }

        public bool TryGetImageRatio(string address, out double ratio) => inner.TryGetImageRatio(address, out ratio);

        public bool TryGetImageRatio(string address, ImageRequestKind kind, out double ratio) => inner.TryGetImageRatio(address, kind, out ratio);

        public bool IsImagePending(string address) => inner.IsImagePending(address);

        public bool IsImagePending(string address, ImageRequestKind kind) => inner.IsImagePending(address, kind);

        public bool TryGetElementSource(Node element, out string address) => inner.TryGetElementSource(element, out address);

        public bool AllowsEmbeddedResource(Node element, string address) => inner.AllowsEmbeddedResource(element, address);

        public bool TryGetCanvas(Node element, out ImageInfo image) => inner.TryGetCanvas(element, out image);

        public bool TryGetStillImage(ImageHandle shown, bool first, out ImageHandle still)
        {
            bool found = inner.TryGetStillImage(shown, first, out still);
            if (found && Asked.TryGetValue(shown.Value, out (string Address, bool Stored, ImageRequestKind Kind) asked))
            {
                Asked.TryAdd(still.Value, asked);
            }

            return found;
        }

        private void Note(bool found, string address, bool stored, in ImageInfo image, ImageRequestKind kind = ImageRequestKind.Default)
        {
            if (found)
            {
                Asked.TryAdd(image.Handle.Value, (address, stored, kind));
            }
        }
    }
}
