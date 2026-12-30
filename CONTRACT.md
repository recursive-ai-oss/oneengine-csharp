# OneEngine core contract

Who writes and who reads the types in `src/OneEngine` and `src/OneEngine.Layout`.

## 1. Node store (`NodeStore`, one per document)

- A node is a slot plus generation (`NodeId`) from creation to release. Slot 0 is the document. Adopting a node into another document gives it a slot there. -1 means no node.
- The DOM columns are flat arrays that double (the selector view and DOM algorithms index them directly). Columns that other components register are paged. No `ref` into either survives the creation of a node.
- `MutableDocument` is the DOM face of the store and exposes it as `Store`. Only it writes the tree, running the DOM Standard's algorithms. `MutableNode` (document, slot, generation) stays. A store made on its own (`new NodeStore()`, a tree built in code) has `CreateElement`, `CreateText`, `SetText`, `Insert` and `Remove`; a document's store refuses them.
- Reads: tree links, `FlatParent`, `FlatChildren`, `ShadowRoot`, `Name`, `Id`, `Classes`, `Text`, `TryGetAttribute`, `AttributeAt`. Spans are good until the next mutation.
- Atoms (`AtomTable`) cover tag and attribute names, ids and classes, one table per document, over a shared seed of the parser's fixed names. `Id(slot)` and `Classes(slot)` are read from the attributes when first asked for; in quirks mode their atoms are lower-cased.
- Pseudo-elements are slots outside the child list, made by style (`AddPseudoElement`) only when a rule can match. They read to the DOM as free slots; `TryGetPseudoElement` says whose they are and `FlatParent` is the owner.
- `ElementState` is the selector-visible state not in the tree. Its owner (input, forms, navigation) calls `SetState`. Form state has three values and also follows attributes: the document holds it (`GetFormState`) and each move appends `State`.
- Other data: `CreateColumn<T>()` for what most nodes have, `CreateSideTable<T>()` for what few have (listeners, scroll offsets, isolated-world wrappers). Both clear a slot when it is released.

## 2. Dirty bits and the change record

`ChangeRecord` says what happened; `Dirt` says what is left to do. A writer appends; it does not know the consequences.

| Writer | Appends | Sets |
|---|---|---|
| DOM face | `Inserted`, `Removed`, `Attribute` (with old value), `Text` | `Boxes` on a parent whose children changed, `StyleSubtree` on inserted nodes, `Layout` on changed text |
| State owners | `State` (old bits) | |
| Style sheets / CSSOM | `Sheets` | |
| Loaders, host | `Resource`, `Environment` | |
| Style engine | | clears `Style`, `StyleSubtree`; sets `Boxes`, `Layout`, `Paint`, `Accessibility` from the old and new style |
| Layout, paint, accessibility | | each clears its own bits |

- Readers: style, layout, paint, accessibility, resize and intersection observers, protocol DOM events, live collections. Each keeps a `long` cursor, starts at `Version` (entries appended before anyone asked are not kept: `Lost`), and calls `Read` until `End`. `Lost` means redo that stage from the tree.
- State: the style engine takes `Hover`, `Active`, `Focus` (with `FocusVisible`) and `Target` from the store. The owner sets the bit on the element itself, or on it and its ancestors: the deepest element that has it is the one. A change of media environment goes through the style engine (`CascadeStyleEngine.SetContext`), which appends `Environment`. Form state set on the document (`SetFormState`, a typed value) appends `State`. A form state has three values (set, set off, or left to the attributes), so readers ask the document, not the bits. A style engine sets `NodeStore.StyleEngine` to itself when made; `NodeStore.EnsureStyle` also calls it for a node that has no style yet.
- Writers report through `NodeStore`, which appends the entry and sets the bits above. DOM face: `NoteInserted` (after linking), `NoteRemoving` (before unlinking), `NoteFlatParentChanged` (slot assignment, a new shadow root), `NoteAttribute`, `NoteText`. Others: `SetState`, `NoteSheets`, `NoteResource`, `NoteEnvironment`. `Boxes` follows the flat tree: it goes on the flat parent. A new shadow root and a slot assignment append no entry; they show in the dirt.
- `MutationObserver` records are queued by the DOM face at mutation time, as now; they do not come from this record.
- `Invalidate(slot, dirt)` marks the node, and "below" on flat-tree ancestors. A stage walks from the root, skips subtrees without its bit in `DirtBelow`, calls `Clean` on each node and `CleanBelow` when the subtree is done. Moving a dirty subtree carries its bits to the new ancestors (DOM face).
- Containment is layout's: box dirty bits say how far the work spreads.

## 3. Computed style

- A computed style is one `OneRender.Style.ComputedValues`, typed values. Only `StyleComputer` makes it, from a `DeclarationSource` (the cascade's style through `OneHtmlSource`, or the C# builder's declarations) and the parent's values. Nothing computes a second representation.
- `Styles` (`OneRender.Style.StyleTable`, one per `NodeStore`; layout's styled tree still has its own) interns them by `StyleId`; `Style(slot)` is a node's id. `Compute` returns an id, `TryGetCached` answers for a cascaded style already computed under the same parent and root.
- `ComputedValues.Difference(old, now)` says what a change dirties.
- Rows are not reference-counted. Whoever keeps ids registers as an `IStyleHolder` and marks them; `ReclaimIfNeeded`, called where no id is held in a local, frees the rest. A change of viewport or preferences empties the table.
- A private row (`TryAllocatePrivate`, `MutableRow`) belongs to one animated element and is written in place.
- What needs fonts, hosts or layout is passed in by layout (`SetFontHost`, `SetUrlKeys`, `ScrollbarRoom`).
- `getComputedStyle` text is made from these values on demand (`ComputedValueText`, and layout's `ComputedStyleSerializer` for used values).

## 4. Boxes, fragments, chunks, commit

- `BoxId` addresses layout's own box columns. Each box has a `Source` node slot (an anonymous box: the nearest element) and a `StyleId`; `ILayoutEngine.PrincipalBox(slot)` goes the other way.
- Fragments are slots of one retained columnar tree (OneRender's `FragmentTree`), each relative to its parent, read on the page thread only; other threads see them through the chunks of a commit. A clean subtree is not laid out again.
- `DisplayChunk` is the unit of caching and damage: an id, a version, bounds and an immutable `DisplayList`, with the clips and transforms around it replayed inside. Same id and version, same pixels. `FrameCommitter` cuts the painted list into chunks at scroll driven transforms and every few dozen items, and copies only chunks whose drawing changed.
- `FrameCommit` holds `Spaces` (a tree by parent index, one for each scroll driven transform), `Layers` in paint order (chunks of one space; unchanged ones are the same objects), `Scrollers`, `Motion` (works out every scroll, fixed, sticky and thumb translation from scroll offsets, with the painter's own arithmetic) and `Damage` as (space, rect in its coordinates).
- Scrolling: the compositor (`OneRender.Image.Compositor`) owns a scroll offset until `ScrollFrame.Version` changes, and draws without the page thread. The page takes the offsets back with `FrameCommitter.SyncScroll`, which flushes nothing. A commit that says `NeedsPage` (anchor scroll shift, perspective on a scroller) is scrolled by the page.

## 5. Threads and flushing

- Each document has one page thread. The store, atoms, styles, boxes and change record are touched only there.
- Other threads see only what a `FrameCommit` reaches, all of it immutable. Arrays behind an `ImmutableArray` are not written after publishing.
- Reads of the tree force nothing. Style reads call `EnsureStyle(slot)`; layout reads call `EnsureLayout(slot, need)`. Each does only what the answer depends on, and on a clean document costs a test and allocates nothing.
- `IStyleEngine.Flush` reads the record from `StyleCursor`, invalidates by the rules, restyles and moves the cursor, even when it restyles only part (the rest stays in `Dirt`). Layout flushes style first; a container query has style and layout call each other per container.
- An unchanged frame allocates and submits nothing.

**Page versions.** The nodes and styles an `InteractivePage` over a `MutableDocument` gives out are of a version of it numbered by slot (`Node.Index` is the slot, not a place in tree order; slots outside the tree read as empty comments).

- A `Node` from the page is good until the page next flushes (a style-only flush included). What outlives that holds a `MutableNode`. The page writes later versions into the same arrays; with `DEBUG` defined, reading a given-up version throws.
- `MutableDocument.Snapshot()` is the page's version when it has one. What it returns is pinned: never written again, at the price of a new copy for the next version. A host that asks at every change uses `DocumentStyles.NodeOf` instead.
- The owner element of a gathered sheet keeps its slot in a later version. Its `Node` may read what that version wrote there.
- Once a page has made a version of a document, every later `Snapshot()` of it is numbered by slot, also after the page is gone.

## 6. Bindings and other repositories

- Other repositories use the public members above; there is no `InternalsVisibleTo` across repositories.
- A binding holds the slot and reads columns. The main world's wrappers are a `NodeColumn<object?>`; each isolated world has a `SideTable`. For detached nodes the value is a weak reference, swapped by the insertion and removal hooks, as now.
- Check a wrapper with `IsAlive(id)`, not the slot alone.
- CSSOM edits engine rules and appends `Sheets`.

## 7. Modules

| Assembly | Holds | Depends on |
|---|---|---|
| `RecursiveAI.OneEngine` | store, change record, computed style, and all of today's `src/OneHtml` (parser, DOM, CSS parser, selectors, cascade) | .NET only |
| `RecursiveAI.OneEngine.Layout` | from OneRender: box tree, layout, painting, layers, hit testing, scrolling, animation, forms, text | core, OneFont; no OneImage |

`RecursiveAI.OneHtml` forwards its types to the core. `RecursiveAI.OneRender` keeps `HtmlRender`, `StyledTree` and the builder; `.Image` and `.Pdf` stay.

| Today | Becomes | Area |
|---|---|---|
| `MutableDocument` columns, `NameTable` | `NodeStore`, `AtomTable` | store |
| `Document` arena | parse result of the OneHtml API only | store |
| `WorkingSnapshot*`, `NodeSlots`, OneRender's flush, `MapTo`, `RemapState` | deleted | store, layout port |
| `DocumentChanges`, `ChangeLog`, `LayoutChangeLog`, per-stage change lists | `ChangeRecord` + `Dirt` (`DocumentChanges` stays for `Commit` callers) | change record |
| `DocumentStyles`, invalidation, `SharedStyles` | one cascade over either node source, returning `StyleId` | selectors and cascade |
| `StyleComputer`, `ComputedValues`, `StyleTable` | in the core; the one computed style, over the cascaded `ComputedStyle` | typed computed style |
| `HtmlFrontEnd`, `StyledTree`'s own columns | layout reads the store; `StyledTree` is a view | layout port |
| `FragmentTree` | stays: the retained fragment tree | — |
| `VisualVersion`, one display list per page | chunks, layers, `FrameCommit` | layers and compositor |
| OneWebRuntime `NodeTable`, `ChangeLog`, CSSOM reserializing | store columns, the record, engine rules | bindings, OneWebRuntime adaptation |
