namespace OneRender.Style;

/// <summary>The axis a scroll or view progress timeline measures (Scroll-driven Animations 1 §2.3.2).</summary>
internal enum TimelineAxisKind : byte
{
    Block,
    Inline,
    X,
    Y,
}

/// <summary>Which scroll container <c>scroll()</c> takes (Scroll-driven Animations 1 §2.2.1).</summary>
internal enum TimelineScrollerKind : byte
{
    Nearest,
    Root,
    Self,
}

/// <summary>What one item of <c>animation-timeline</c> names.</summary>
internal enum TimelineRefKind : byte
{
    Auto,
    None,
    Name,
    Scroll,
    View,
}

/// <summary>One item of <c>animation-timeline</c>.</summary>
internal readonly record struct TimelineRef(TimelineRefKind Kind, string? Name, TimelineScrollerKind Scroller, TimelineAxisKind Axis, Length InsetStart, Length InsetEnd)
{
    public static TimelineRef Auto => new(TimelineRefKind.Auto, null, default, default, Length.Auto, Length.Auto);
}

/// <summary>A named timeline range (Scroll-driven Animations 1 §3.1); <see cref="Normal"/> and <see cref="Whole"/> name no range.</summary>
internal enum TimelineRangeName : byte
{
    Normal,
    Whole,
    Cover,
    Contain,
    Entry,
    Exit,
    EntryCrossing,
    ExitCrossing,
}

/// <summary>One end of an attachment range: <c>animation-range-start</c> or <c>-end</c>.</summary>
internal readonly record struct TimelineRangeEdge(TimelineRangeName Range, Length Offset);

/// <summary>
/// The timeline properties of an element (Scroll-driven Animations 1, CSS Animations 2). An element that declares none of them has none
/// of these objects, and one that is made is never changed: a property that differs makes a new one.
/// </summary>
internal sealed record TimelineStyle
{
    public TimelineRef[] Timelines { get; init; } = [TimelineRef.Auto];

    public TimelineRangeEdge[] RangeStart { get; init; } = [default];

    public TimelineRangeEdge[] RangeEnd { get; init; } = [default];

    public string?[] ScrollNames { get; init; } = [];

    public TimelineAxisKind[] ScrollAxes { get; init; } = [TimelineAxisKind.Block];

    public string?[] ViewNames { get; init; } = [];

    public TimelineAxisKind[] ViewAxes { get; init; } = [TimelineAxisKind.Block];

    public (Length Start, Length End)[] ViewInsets { get; init; } = [(Length.Auto, Length.Auto)];

    public string[] Scope { get; init; } = [];

    public bool ScopeAll { get; init; }

    public static readonly TimelineStyle Initial = new();

    /// <summary>A copy with the lengths of one property scaled, for a value taken over from an element with another zoom.</summary>
    public TimelineStyle Scaled(PropertyId id, double f) => id switch
    {
        PropertyId.AnimationTimeline => this with { Timelines = Array.ConvertAll(Timelines, r => r with { InsetStart = r.InsetStart.Scaled(f), InsetEnd = r.InsetEnd.Scaled(f) }) },
        PropertyId.AnimationRangeStart => this with { RangeStart = Array.ConvertAll(RangeStart, e => e with { Offset = e.Offset.Scaled(f) }) },
        PropertyId.AnimationRangeEnd => this with { RangeEnd = Array.ConvertAll(RangeEnd, e => e with { Offset = e.Offset.Scaled(f) }) },
        _ => this with { ViewInsets = Array.ConvertAll(ViewInsets, i => (i.Start.Scaled(f), i.End.Scaled(f))) },
    };

    public bool Scopes(string name) => ScopeAll || Array.IndexOf(Scope, name) >= 0;

    /// <summary>Whether the element attaches its animations to something other than the document's time.</summary>
    public bool Equals(TimelineStyle? other) => other is not null && (ReferenceEquals(this, other)
        || (ScopeAll == other.ScopeAll && Timelines.AsSpan().SequenceEqual(other.Timelines) && RangeStart.AsSpan().SequenceEqual(other.RangeStart)
            && RangeEnd.AsSpan().SequenceEqual(other.RangeEnd) && ScrollNames.AsSpan().SequenceEqual(other.ScrollNames) && ScrollAxes.AsSpan().SequenceEqual(other.ScrollAxes)
            && ViewNames.AsSpan().SequenceEqual(other.ViewNames) && ViewAxes.AsSpan().SequenceEqual(other.ViewAxes) && ViewInsets.AsSpan().SequenceEqual(other.ViewInsets)
            && Scope.AsSpan().SequenceEqual(other.Scope)));

    public override int GetHashCode() => HashCode.Combine(Timelines.Length, ScrollNames.Length, ViewNames.Length, Scope.Length, ScopeAll);
}
