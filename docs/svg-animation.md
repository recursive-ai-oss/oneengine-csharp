# SVG animation

`animate`, `set`, `animateTransform` and `animateMotion` (with `mpath`) run as SVG Animations 2 and the SMIL Animation timing model
describe. This page records what those leave open, and what is not done.

## Clock

- There is one time container for each outermost `svg`. Document time 0 is the page's animation start time, or the time given to
  `InteractivePage.StartSvgTimelines` (a browser starts it when the document has loaded).
- A still picture is sampled at `HtmlPageOptions.AnimationTime`; without one it shows no animation, as for CSS animations.
- The state at a time depends only on the elements and on the instance times script and events have given. Seeking backwards runs
  the timeline again from 0, and sends the events of the replayed intervals again.
- `beginEvent`, `endEvent` and `repeatEvent` are sent from `Advance`, never from inside the call that caused them. One advance that
  passes several repeats sends one `repeatEvent`, for the latest.

## Values

- An attribute that is a presentation attribute is animated as a CSS property unless `attributeType` is `XML`. An `!important`
  declaration wins over it, and so does a CSS animation.
- Numbers and lengths in different units are compared as user units; percentages are of the nearest viewport. A `calc()` of one
  term is read; a `calc()` of several is not.
- Path data interpolates when the two have the same commands, whether written absolute or relative, and is written absolute.
- An `animateMotion` with a `path` and no `keyPoints` moves at a constant speed. With `values` or `from`/`to` and a `calcMode`
  other than `paced`, each pair of points takes the same share of time.

## Bounds

4,096 animation elements in a document, 1,000 entries in a values list, 256 conditions in a begin or end list, 1,024 instance times
of an element, and 10,000 interval boundaries in one advance. Intervals that chain on each other without end go on from where they
stopped at the next advance.

## Not done

- Animating the `width` or `height` of the outermost `svg` does not resize its box.
- `wallclock()` values never resolve.
- Elements in the copy a `use` element makes receive no events of their own.
