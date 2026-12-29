using OneRender.Painting;

namespace OneRender.Interaction;

// The paint of a page shown in a frame. It goes into a list the page keeps, so that a change in the frame's document rewrites the items
// that changed, as it does for a top-level page; the painter of the page around then copies the list into its own.
public sealed partial class InteractivePage
{
    private sealed class FrameList
    {
        public readonly Painter Painter = new();
        public readonly RetainedDisplayList List = new();
        public bool? EmbedderDark;
        public int Scroll;

        // A document whose changes are too large to patch is painted directly for a while: the list and the copy would cost on top.
        public int Fulls;
        public int Direct;
    }

    private FrameList? _frameList;

    // A repaint into the frame list is running: it is not what the host sees, so nothing is reported to the host.
    private bool _asFrame;

    /// <summary>How many frame paints of this page were patches of the kept list (a diagnostic for tests).</summary>
    internal int FramePatches => _frameList is { } kept ? kept.Painter.PatchedPaints + kept.Painter.UnitRepaints : 0;

    // Appends what a paint of this page with these options gives to the list, and returns the painter that painted it. Null when this
    // page has to be painted directly into the list around it.
    internal Painter? PaintAsFrame(DisplayList into, ulong salt, in PaintOptions options, CancellationToken cancellationToken)
    {
        // A page with frames of its own takes its ids from the list around it, and media and view transitions are followed by the host.
        if (_asFrame || _disposed || HasPendingChanges || HasViewTransitions || _page.Form.MediaCount != 0 || _page.Boxes.Styled.HasEmbedded)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        FrameList kept = _frameList ??= new FrameList();
        if (kept.Direct > 0)
        {
            kept.Direct--;
            _repaintList = null;
            return null;
        }

        if (kept.EmbedderDark != options.EmbedderDarkScheme)
        {
            kept.EmbedderDark = options.EmbedderDarkScheme;
            _repaintList = null;
        }

        _asFrame = true;
        bool done = false;
        try
        {
            if (ReferenceEquals(_repaintPainter, kept.Painter) && ReferenceEquals(_repaintList, kept.List))
            {
                // A frame's page is not always told of pictures that arrived or moved on: the source is asked, as a fresh paint would.
                if (kept.Painter.ImagesMoved(options.Images))
                {
                    if (!kept.Painter.TrySwapImageFrames(kept.List, options.Images) || kept.Painter.ImagesMoved(options.Images))
                    {
                        _repaintList = null;
                    }

                    _visualEvents++;
                }

                if (_repaintList is not null && kept.Scroll != _page.Scroll.Version)
                {
                    if (kept.Painter.PatchScroll(kept.List) < 0)
                    {
                        _repaintList = null;
                    }

                    // The list may have been painted again from the layout as it stood.
                    _visualEvents++;
                }
            }

            PaintOptions mine = options with { Editing = null, HostEditing = null };
            bool patchable = ReferenceEquals(_repaintPainter, kept.Painter) && ReferenceEquals(_repaintList, kept.List);
            int commits = kept.List.Commits;
            Repaint(kept.Painter, kept.List, in mine);
            if (patchable)
            {
                // Only a paint of the whole list commits it.
                kept.Fulls = kept.List.Commits == commits ? 0 : Math.Min(kept.Fulls + 1, 8);
                kept.Direct = kept.Fulls < 2 ? 0 : Math.Min(1 << (kept.Fulls - 1), 32);
            }

            kept.Scroll = _page.Scroll.Version;
            done = true;
        }
        finally
        {
            _asFrame = false;
            if (!done)
            {
                _repaintList = null;
            }
        }

        kept.List.ClearDamage();
        into.Append(kept.List.Current, salt);
        return kept.Painter;
    }
}
