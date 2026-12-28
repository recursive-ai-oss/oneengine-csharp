# View transitions

Transitions of CSS View Transitions 1 and 2: same-document ones of the document and of single elements, and cross-document ones. The engine holds no promises and calls no script.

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

## What is captured

Names and classes are tree-scoped: a transition reads those declared in the node tree of its root element. The element of a scoped
transition takes part as `root` unless a declaration says otherwise. An element cut into several fragments takes no part, and one
scaled to nothing has an empty picture. A captured element stays flat in 3D while it is captured. A picture shown at its own size
and only moved is placed on whole device pixels. The `-ua-view-transition-*` keyframes may be named by any animation of the page.

## Hit testing

For pointer input, the cursor and `ElementFromPoint` alike: while the update callback works, every point of the viewport is on
the document element (of a scoped transition: every point of its element is on that element). While the pseudo-elements animate,
a hit on one that takes pointer events is a hit on the element the transition belongs to, and captured elements, which the
pseudo-elements show in their place, are not hit.

## Transitions of one element

`StartViewTransition(scope, types)` starts a scoped transition. Only the element and what is in it take part, its pseudo-elements
are laid out in its border box and painted over its content, clear of its scrolling, overflow clip, opacity and filters but
inside its transforms, and transitions of other elements and of the document run beside it. `GetActiveViewTransition(scope)`,
`AnimateViewTransition(scope, ...)` and `GetViewTransitionValue(scope, ...)` address it. The element is skipped with
`InvalidState` when it is not rendered, is a non-atomic inline or is a part of a table other than a cell or caption.

Not done for scoped transitions: the layout and size containment of the element and
`:active-view-transition` on the element.

## Cross-document transitions

The host decides whether a navigation has one (CSS View Transitions 2 section 12.5): both documents say
`@view-transition { navigation: auto }`, they are of the same origin, no redirect crossed origins and it is not a reload.
Nothing of a page may otherwise reach the next.

1. After `pageswap`, the old page calls `CaptureOutboundViewTransition(types)`. It returns a `ViewTransitionSnapshot`, or why
   there is none. A snapshot holds display list items and geometry, no reference to the page, and takes at most about 16 MiB.
2. At its first rendering opportunity the new page calls `StartInboundViewTransition(snapshot, types)`, dispatches
   `pagereveal`, then calls `UpdateCallbackSettled(true)`. No `CallUpdateCallback` event is raised.

Images are carried by address, made absolute against the old document, and asked for again of the new page's `IImageSource`
when the new state is taken. `UnresolvedImages` names those it does not have; canvases, video frames and pictures inside
nested documents have no address and are left out, which an empty string in the list says.

## Nested groups

`view-transition-group` nests a group in the group of an ancestor that has a name. The holder gets a
`::view-transition-group-children` box after its image pair, so nested groups paint over its picture, as Chrome paints them (the
pseudo-element tree drawing in CSS View Transitions 2 section 5.2 lists the two the other way round). The box has the holder's
border widths, radii and corner shapes, transparent, so `overflow: clip` on it clips the nested groups as the element clipped its
descendants.

## Not done

- Reading the `@view-transition` rule: whether a navigation has a transition is the host's to decide.
- `waitUntil`, `object-view-box`, generated boxes with a name.
- An inline element split over lines is captured by its first fragment.
- The pictures and the overlay are rebuilt at every frame, so frames of a transition allocate.
- The overlay paints over viewport scrollbars.

At most 1,024 names and 1,024 types are taken; a page with more names has its transition skipped.
