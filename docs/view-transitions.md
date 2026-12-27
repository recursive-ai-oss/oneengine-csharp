# View transitions

Same-document transitions of CSS View Transitions 1 and 2. The engine holds no promises and calls no script.

## What a host does

1. `StartViewTransition(types)` starts a transition and returns it. A transition already running is skipped.
2. At each rendering update, after the resize observers and before painting, call `RunViewTransitionSteps` while
   `ActiveViewTransition` is not null. The first one takes the old state; while the pseudo-elements animate, `Advance` moves them
   and `RunViewTransitionSteps` follows the page and ends the transition when no animation is left.
3. Drain `TryDequeueViewTransitionEvent`, also after `StartViewTransition` and `Skip`:
   - `CallUpdateCallback`: run the callback; when its promise settles, resolve or reject `updateCallbackDone`, then call
     `ViewTransition.UpdateCallbackSettled`.
   - `Ready` and `ReadyRejected` settle `ready`.
   - `Finished`: `finished` follows `updateCallbackDone`.

Script reaches the pseudo-elements through `AnimateViewTransition`, `GetViewTransitionValue`, `GetAnimations` (the document
element's subtree) and `PageAnimation.ViewTransitionPseudoElement`.

## What is painted

Before the old state is taken, the page. From then until the update settles, the picture of the old state. While the
transition animates, what is left of the document and, above it, the pseudo-element tree. Both `Repaint` and `HtmlPage.Paint`
show this. The pictures are ordinary display list items.

A captured element is painted as a stacking context of its own. The picture of the document element includes the canvas.

## Not done

- Cross-document transitions (`@view-transition`), element-scoped transitions and nested `view-transition-group`.
- `waitUntil`, `object-view-box`, generated boxes with a name.
- Pointer input and `ElementsFromPoint` ignore the overlay; `ElementFromPoint` reports the document element.
- An inline element split over lines is captured by its first fragment.
- The pictures and the overlay are rebuilt at every frame, so frames of a transition allocate.
- The overlay paints over viewport scrollbars.

At most 1,024 names and 1,024 types are taken; a page with more names has its transition skipped.
