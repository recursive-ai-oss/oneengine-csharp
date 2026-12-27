# View transitions

Same-document transitions of CSS View Transitions 1 and 2, of the document and of single elements. The engine holds no promises and calls no script.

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

## Transitions of one element

`StartViewTransition(scope, types)` starts a scoped transition. Only the element and what is in it take part, its pseudo-elements
are laid out in its border box and painted over its content, clear of its scrolling, overflow clip, opacity and filters but
inside its transforms, and transitions of other elements and of the document run beside it. `GetActiveViewTransition(scope)`,
`AnimateViewTransition(scope, ...)` and `GetViewTransitionValue(scope, ...)` address it. The element is skipped with
`InvalidState` when it is not rendered, is a non-atomic inline or is a part of a table other than a cell or caption.

Not done for scoped transitions: the layout and size containment of the element, hit testing through the pseudo-elements and
`:active-view-transition` on the element.

## Nested groups

`view-transition-group` nests a group in the group of an ancestor that has a name. The holder gets a
`::view-transition-group-children` box after its image pair, so nested groups paint over its picture, as Chrome paints them (the
pseudo-element tree drawing in CSS View Transitions 2 section 5.2 lists the two the other way round). The box has the holder's
border widths, radii and corner shapes, transparent, so `overflow: clip` on it clips the nested groups as the element clipped its
descendants.

## Not done

- Cross-document transitions (`@view-transition`).
- `waitUntil`, `object-view-box`, generated boxes with a name.
- Pointer input and `ElementsFromPoint` ignore the overlay; `ElementFromPoint` reports the document element.
- An inline element split over lines is captured by its first fragment.
- The pictures and the overlay are rebuilt at every frame, so frames of a transition allocate.
- The overlay paints over viewport scrollbars.

At most 1,024 names and 1,024 types are taken; a page with more names has its transition skipped.
