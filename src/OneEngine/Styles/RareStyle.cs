using System;
using System.Collections.Generic;
using OneRender.Animation;
using OneRender.Painting;
using OneRender.Style;

namespace RecursiveAI.OneEngine;

public sealed partial record RareStyle
{
    /// <summary><c>scrollbar-width</c> (CSS Scrollbars 1 §3); not inherited.</summary>
    public ScrollbarWidthKind ScrollbarWidth { get; internal set; } = ScrollbarWidthKind.Auto;

    internal CustomScrollbar? CustomScrollbar { get; set; }

    /// <summary><c>scrollbar-gutter</c> (CSS Overflow 4 §3); not inherited.</summary>
    public ScrollbarGutterKind ScrollbarGutter { get; internal set; } = ScrollbarGutterKind.Auto;

    /// <summary><c>touch-action</c>; not inherited. The gestures the element itself allows; the effective set of a touch is the intersection up the ancestors to the scroller.</summary>
    public TouchActionKinds TouchAction { get; internal set; } = TouchActionKinds.Auto;

    internal bool ScrollInitialTarget { get; set; }

    /// <summary><c>overflow-anchor</c> (CSS Scroll Anchoring 1 §3); not inherited.</summary>
    public OverflowAnchorKind OverflowAnchor { get; internal set; } = OverflowAnchorKind.Auto;

    /// <summary><c>scroll-behavior</c>; not inherited.</summary>
    public ScrollBehaviorKind ScrollBehavior { get; internal set; } = ScrollBehaviorKind.Auto;

    /// <summary>The anchor-positioning properties of the style, or null when none is set (every property has its initial value).</summary>
    internal AnchorStyle? AnchorData { get; set; }

    /// <summary>The axis of <c>scroll-snap-type</c>; <see cref="ScrollSnapAxis.None"/> for <c>none</c>.</summary>
    public ScrollSnapAxis ScrollSnapType { get; internal set; } = ScrollSnapAxis.None;

    /// <summary>The strictness of <c>scroll-snap-type</c>; <see cref="ScrollSnapStrictness.Proximity"/> when not written.</summary>
    public ScrollSnapStrictness ScrollSnapStrictness { get; internal set; } = ScrollSnapStrictness.Proximity;

    /// <summary>The block-axis value of <c>scroll-snap-align</c>.</summary>
    public ScrollSnapAlignKind ScrollSnapAlignBlock { get; internal set; } = ScrollSnapAlignKind.None;

    /// <summary>The inline-axis value of <c>scroll-snap-align</c>; equal to the block value when one value was written.</summary>
    public ScrollSnapAlignKind ScrollSnapAlignInline { get; internal set; } = ScrollSnapAlignKind.None;

    internal OverscrollKind OverscrollX { get; set; } = OverscrollKind.Auto;

    internal OverscrollKind OverscrollY { get; set; } = OverscrollKind.Auto;

    /// <summary><c>scroll-snap-stop</c>.</summary>
    public ScrollSnapStopKind ScrollSnapStop { get; internal set; } = ScrollSnapStopKind.Normal;

    /// <summary><c>scroll-margin-top</c> in px.</summary>
    public double ScrollMarginTop { get; internal set; }

    /// <summary><c>scroll-margin-right</c> in px.</summary>
    public double ScrollMarginRight { get; internal set; }

    /// <summary><c>scroll-margin-bottom</c> in px.</summary>
    public double ScrollMarginBottom { get; internal set; }

    /// <summary><c>scroll-margin-left</c> in px.</summary>
    public double ScrollMarginLeft { get; internal set; }

    /// <summary><c>scroll-padding-top</c>: <c>auto</c> or a length or percentage of the scrollport.</summary>
    public Length ScrollPaddingTop { get; internal set; } = Length.Auto;

    /// <summary><c>scroll-padding-right</c>.</summary>
    public Length ScrollPaddingRight { get; internal set; } = Length.Auto;

    /// <summary><c>scroll-padding-bottom</c>.</summary>
    public Length ScrollPaddingBottom { get; internal set; } = Length.Auto;

    /// <summary><c>scroll-padding-left</c>.</summary>
    public Length ScrollPaddingLeft { get; internal set; } = Length.Auto;

    /// <summary><c>appearance</c> (CSS UI 4 §6.1): <see cref="AppearanceKind.None"/> draws a form control as an ordinary box; every other keyword is the native look. Not inherited.</summary>
    public AppearanceKind Appearance { get; internal set; } = AppearanceKind.Auto;

    /// <summary>How <c>content</c> generates boxes.</summary>
    public ContentKind Content { get; internal set; }

    /// <summary>The concatenated strings of <c>content</c> when <see cref="Content"/> is <see cref="ContentKind.Text"/>; the value as written when it is <see cref="ContentKind.Other"/>; otherwise empty.</summary>
    public string ContentText { get; internal set; } = string.Empty;

    /// <summary>The alternative text after the <c>/</c> of <c>content: "x" / "alt"</c> as written (CSS Generated Content 3 section 2), read back by <c>getComputedStyle()</c>; empty when there is none. Only kept for <see cref="ContentKind.Text"/>.</summary>
    public string ContentAlt { get; internal set; } = string.Empty;

    /// <summary>The image of <c>content</c> when it is a single <c>&lt;image&gt;</c> (<c>url()</c>, <c>image-set()</c>, a gradient), which replaces the element or fills an anonymous replaced box inside a pseudo-element (CSS Generated Content 3 section 2); <see cref="ImageSpec.None"/> otherwise.</summary>
    public ImageSpec ContentImage { get; internal set; } = ImageSpec.None;

    /// <summary>The <c>column-rule-width</c>, <c>-style</c> and <c>-color</c> lists (CSS Gaps 1 §4).</summary>
    internal GapRuleSet ColumnRules { get; set; } = GapRuleSet.Default;

    /// <summary>The <c>row-rule-width</c>, <c>-style</c> and <c>-color</c> lists.</summary>
    internal GapRuleSet RowRules { get; set; } = GapRuleSet.Default;

    internal RuleBreakKind ColumnRuleBreak { get; set; }

    internal RuleBreakKind RowRuleBreak { get; set; }

    internal RuleVisibilityKind ColumnRuleVisibility { get; set; }

    internal RuleVisibilityKind RowRuleVisibility { get; set; }

    internal RuleInsets ColumnRuleInsets { get; set; }

    internal RuleInsets RowRuleInsets { get; set; }

    /// <summary><c>rule-overlap: column-over-row</c>; false for the initial <c>row-over-column</c>.</summary>
    internal bool RuleColumnOverRow { get; set; }

    /// <summary><c>break-before</c>.</summary>
    public BreakKind BreakBefore { get; internal set; }

    /// <summary><c>break-after</c>.</summary>
    public BreakKind BreakAfter { get; internal set; }

    /// <summary><c>break-inside</c>.</summary>
    public BreakInsideKind BreakInside { get; internal set; }

    /// <summary>The page name <c>page</c> gives the box (Paged Media 3 §7.3), or null for <c>auto</c> all the way up. Inherited, because <c>auto</c> means the parent's name.</summary>
    public string? PageName { get; internal set; }

    /// <summary><c>box-decoration-break</c>.</summary>
    public BoxDecorationBreakKind BoxDecorationBreak { get; internal set; }

    /// <summary><c>transition-property</c>, one entry per transition (CSS Transitions 1 §2.1). Initially <c>all</c>.</summary>
    internal TransitionTarget[] TransitionProperty { get; set; } = [TransitionTarget.All];

    /// <summary><c>transition-duration</c> in seconds, repeated to the length of <see cref="TransitionProperty"/> when used.</summary>
    internal double[] TransitionDuration { get; set; } = [0];

    /// <summary><c>transition-timing-function</c>.</summary>
    internal EasingFunction[] TransitionTimingFunction { get; set; } = [EasingFunction.Ease];

    /// <summary><c>transition-delay</c> in seconds.</summary>
    internal double[] TransitionDelay { get; set; } = [0];

    /// <summary><c>transition-behavior</c>: true for <c>allow-discrete</c>.</summary>
    internal bool[] TransitionBehavior { get; set; } = [false];

    /// <summary><c>animation-duration</c> in seconds; NaN for <c>auto</c>, which behaves as 0s on the document timeline.</summary>
    internal double[] AnimationDuration { get; set; } = [double.NaN];

    /// <summary><c>animation-timing-function</c>.</summary>
    internal EasingFunction[] AnimationTimingFunction { get; set; } = [EasingFunction.Ease];

    /// <summary><c>animation-delay</c> in seconds.</summary>
    internal double[] AnimationDelay { get; set; } = [0];

    /// <summary><c>animation-iteration-count</c>; infinity for <c>infinite</c>.</summary>
    internal double[] AnimationIterationCount { get; set; } = [1];

    /// <summary><c>animation-direction</c>.</summary>
    internal AnimationDirectionKind[] AnimationDirection { get; set; } = [AnimationDirectionKind.Normal];

    /// <summary><c>animation-fill-mode</c>.</summary>
    internal AnimationFillKind[] AnimationFillMode { get; set; } = [AnimationFillKind.None];

    /// <summary><c>animation-play-state</c>: true for <c>running</c>.</summary>
    internal bool[] AnimationPlayState { get; set; } = [true];

    /// <summary><c>reading-flow</c> (CSS Display 4 section 5): a <c>ReadingFlowKind</c>; 0 is <c>normal</c>.</summary>
    internal byte ReadingFlow { get; set; }

    /// <summary><c>reading-order</c> (CSS Display 4 section 5.1): the ordinal group of an item of a reading flow container; 0 initially.</summary>
    internal int ReadingOrder { get; set; }

    /// <summary><c>frame-sizing</c> (CSS Sizing 4 section 6): 0 is <c>auto</c>, 1 is <c>content-height</c>.</summary>
    internal byte FrameSizing { get; set; }

    /// <summary><c>scroll-marker-group</c> (CSS Overflow 5 section 3.2): 0 none, 1 before, 2 after; 4 is added for tabs, 0 for links.</summary>
    internal byte ScrollMarkerGroup { get; set; }

    /// <summary><c>block-step-size</c> (CSS Rhythm 1 section 2.1): the step unit in px; 0 is <c>none</c> (a zero length changes nothing either).</summary>
    internal double BlockStepSize { get; set; }

    /// <summary><c>block-step-insert</c> (section 2.2): 0 margin-box, 1 padding-box, 2 content-box.</summary>
    internal byte BlockStepInsert { get; set; }

    /// <summary><c>block-step-align</c> (section 2.3): 0 auto, 1 center, 2 start, 3 end.</summary>
    internal byte BlockStepAlign { get; set; }

    /// <summary><c>block-step-round</c> (section 2.4): 0 up, 1 down, 2 nearest.</summary>
    internal byte BlockStepRound { get; set; }

    /// <summary><c>max-lines</c> (CSS Overflow 4 section 5.2): the integer, or 0 when none was given.</summary>
    internal int MaxLines { get; set; }

    /// <summary>Whether <c>max-lines</c> includes <c>auto</c> (the initial value is <c>auto</c> alone).</summary>
    internal bool MaxLinesAuto { get; set; } = true;

    /// <summary><c>continue</c> (section 5.3): 0 normal, 1 discard, 2 collapse, 3 -webkit-legacy.</summary>
    internal byte Continue { get; set; }

    /// <summary>
    /// <c>shape-outside</c> when it names a basic shape or a box (CSS Shapes 1 §6.1): the shape or box with its reference box, or null. The reference box
    /// is <see cref="GeometryBox.MarginBox"/> unless one was written.
    /// </summary>
    internal ClipPathSpec? ShapeOutline { get; set; }

    /// <summary><c>shape-outside</c> when it names an image: the image, or null.</summary>
    internal ImageSpec? ShapeImage { get; set; }

    /// <summary><c>shape-margin</c> (CSS Shapes 1 §6.2): a length or percentage of the containing block's inline size; zero initially.</summary>
    internal Length ShapeMargin { get; set; } = Length.Zero;

    /// <summary><c>shape-image-threshold</c> (CSS Shapes 1 §6.3): the least alpha, 0 to 1, that counts as inside the shape; zero initially.</summary>
    internal double ShapeImageThreshold { get; set; }

    /// <summary><c>app-region</c> (non-standard, as shells use it): 0 none, 1 drag, 2 no-drag. Not inherited.</summary>
    public AppRegionKind AppRegion { get; internal set; }

    /// <summary><c>resize</c> (CSS UI 4 §5.1) as a <c>ResizeKind</c>; 0 is <c>none</c>. Not inherited.</summary>
    public ResizeKind Resize { get; internal set; }

    /// <summary><c>text-box-trim</c> (CSS Inline 3 section 6.2): 0 none, 1 trim-start, 2 trim-end, 3 trim-both. Not inherited.</summary>
    internal byte TextBoxTrim { get; set; }

    /// <summary><c>initial-letter</c> (CSS Inline 3 section 7.3), the size in lines; 0 is <c>normal</c>. Not inherited.</summary>
    internal double InitialLetterSize { get; set; }

    /// <summary>The sink of <c>initial-letter</c> in lines: the integer, 1 for raise, or the size floored for drop.</summary>
    internal int InitialLetterSink { get; set; }

    /// <summary>
    /// How far the first line of the box is pushed down so a raised initial letter fits above it, in px. Set by the front end on the block
    /// that owns an initial letter, never by a declaration.
    /// </summary>
    internal double InitialLetterShift { get; set; }

    /// <summary>True on a block whose <c>::first-letter</c> is an initial letter: the letter takes the first line's <c>text-indent</c>.</summary>
    internal bool InitialLetterOwner { get; set; }

    /// <summary><c>animation-name</c>; a null entry is <c>none</c>.</summary>
    internal string?[] AnimationName { get; set; } = [null];
}
