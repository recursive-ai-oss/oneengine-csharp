using OneRender.Layout;
using OneRender.Painting;
using OneRender.Tree;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

// Hit testing while view transitions run (CSS View Transitions 1 sections 4.2 and 7.1): the pseudo-elements lie over what they belong
// to and a hit on one is a hit on that element, and what the pseudo-elements show in its place is not there to be hit.
public sealed partial class InteractivePage
{
    private HitResult[]? _underTransitionMade;
    private HitResult[] _underTransition => _underTransitionMade ??= new HitResult[64];

    // The targets at a point, topmost first, while a transition is active.
    internal int CollectInTransition(HitTester tester, double x, double y, Span<HitResult> results)
    {
        int n = tester.CollectPage(x, y, _underTransition);
        if (n == 0 || results.IsEmpty)
        {
            _underTransition.AsSpan(0, n).Clear();
            return 0;
        }

        if (_transition is { } document)
        {
            if (document.Transition.Phase == ViewTransitionPhase.UpdateCallbackCalled)
            {
                n = OnDocumentElement(x, y);
            }
            else if (document.Transition.Phase == ViewTransitionPhase.Animating)
            {
                n = HitsOverlay(document, x, y) ? OnDocumentElement(x, y) : WithoutCaptured(document, n);
                if (n == 0)
                {
                    n = OnDocumentElement(x, y);
                }
            }
        }

        foreach (ActiveTransition active in _scoped)
        {
            ViewTransitionPhase phase = active.Transition.Phase;
            if (phase is not (ViewTransitionPhase.UpdateCallbackCalled or ViewTransitionPhase.Animating))
            {
                continue;
            }

            // Only where the scope shows: what is painted above it keeps its hits.
            bool inScope = Within(_underTransition[0].Element, active.ScopeStyled);
            if (inScope && phase == ViewTransitionPhase.Animating && !HitsOverlay(active, x, y))
            {
                n = WithoutCaptured(active, n);
                inScope = n == 0;
            }

            if (inScope && ScopeFragment(active) is var fragment and >= 0)
            {
                _underTransition[0] = new HitResult(_page.Styled.Make(active.ScopeStyled), _page.Fragments.Make(fragment), x, y, default, -1);
                n = 1;
            }
        }

        int kept = Math.Min(n, results.Length);
        _underTransition.AsSpan(0, kept).CopyTo(results);
        _underTransition.AsSpan().Clear();
        return kept;
    }

    private static bool Within(StyledNode node, int ancestor)
    {
        for (; !node.IsNull; node = node.Parent)
        {
            if (node.Index == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // Takes out of the hits what the transition's pseudo-elements show in place of the page; returns how many are left.
    private int WithoutCaptured(ActiveTransition active, int count)
    {
        int kept = 0;
        for (int i = 0; i < count; i++)
        {
            bool captured = false;
            for (StyledNode node = _underTransition[i].Element; !node.IsNull && !captured; node = node.Parent)
            {
                // A document whose element is captured is seen through the pseudo-elements alone.
                captured = active.Paint.Hidden.Contains(node.Index) || (active.Paint.HideDocument && (active.Scope.IsNull || node.Index == active.ScopeStyled));
            }

            if (!captured)
            {
                _underTransition[kept++] = _underTransition[i];
            }
        }

        return kept;
    }

    private int OnDocumentElement(double x, double y)
    {
        Node element = ViewTransitionOverlay.DocumentElement(CurrentStyleSource().Document);
        StyledNode node = element.IsNull ? default : _page.Styled.FindBySource(element.Index);
        if (node.IsNull)
        {
            return 0;
        }

        foreach ((_, int fragment) in Painter.FragmentsOf(_page.Fragments, new Dictionary<int, bool> { [node.Index] = true }))
        {
            _underTransition[0] = new HitResult(node, _page.Fragments.Make(fragment), x, y, default, -1);
            return 1;
        }

        return 0;
    }

    // Whether the point is on a pseudo-element of the transition that takes pointer events.
    private bool HitsOverlay(ActiveTransition active, double x, double y)
    {
        if (active.Overlay is not { } overlay)
        {
            return false;
        }

        (_, double width, double height) = OverlayBox(active);
        if (!active.Scope.IsNull)
        {
            int fragment = ScopeFragment(active);
            if (fragment < 0)
            {
                return false;
            }

            Layout.Rect box = _hits.ToViewport(_page.Fragments.Make(fragment), _page.Fragments.BorderBoxOf(fragment));
            x -= box.X;
            y -= box.Y;
        }

        var tester = new HitTester(overlay.Fragments, null, width, height) { Fonts = _page.Options.Fonts };
        tester.Rebuild();
        var found = new HitResult[8];
        int n = tester.HitTestAll(x, y, found);
        for (int i = 0; i < n; i++)
        {
            // The first styled node stands for the originating element, which is not itself one of the pseudo-elements.
            if (found[i].Element.Index != 0)
            {
                return true;
            }
        }

        return false;
    }
}
