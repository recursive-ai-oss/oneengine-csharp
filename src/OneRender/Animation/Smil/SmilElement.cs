using RecursiveAI.OneHtml;

namespace OneRender.Animation.Smil;

internal enum SmilKind : byte
{
    Animate,
    Set,
    Transform,
    Motion,

    /// <summary>A <c>discard</c> or unknown timed element is not run.</summary>
    None,
}

internal enum SmilRestart : byte
{
    Always,
    WhenNotActive,
    Never,
}

/// <summary>One interval of an animation element, in seconds of document time.</summary>
internal readonly record struct SmilInterval(double Begin, double End, int Serial);

/// <summary>
/// One animation element: its timing as written, the instance times it has collected, and the interval it is in (SMIL Animation 3,
/// "the SMIL timing model").
/// </summary>
internal sealed class SmilElement
{
    /// <summary>Most instance times of one kind an element keeps; the oldest go first.</summary>
    public const int MaxInstances = 1024;

    public required ulong Key { get; init; }

    public required SmilKind Kind { get; init; }

    /// <summary>The element in the document the timeline last looked at.</summary>
    public Node Node;

    public Node Target;

    public int Order;

    // Timing as written.
    public string Signature = string.Empty;
    public List<SmilSyntax.Condition> Begins = [];
    public List<SmilSyntax.Condition>? Ends;
    public double Simple = double.PositiveInfinity;
    public double RepeatCount = double.NaN;
    public double RepeatDur = double.NaN;
    public double Min;
    public double Max = double.PositiveInfinity;
    public SmilRestart Restart;
    public bool Freeze;

    // Times that came from script and events: they stay when the timeline is run again from its start.
    public List<double> BeginTimes = [];
    public List<double> EndTimes = [];

    // Times that come from other elements' intervals, by (condition, interval); made again when the timeline is.
    public Dictionary<(bool Begin, int Condition, long Source), double> Synced = [];

    public SmilInterval? Current;
    public SmilInterval? Previous;
    public bool Active;
    public int Iteration;

    /// <summary>The document time the element joined its timeline at; repeats before it are not told to listeners.</summary>
    public double Since;

    public void Reset()
    {
        Synced.Clear();
        Current = null;
        Previous = null;
        Active = false;
        Iteration = 0;
        Since = 0;
    }

    public static void Add(List<double> times, double time)
    {
        if (times.Count >= MaxInstances)
        {
            times.RemoveAt(0);
        }

        times.Add(time);
    }

    /// <summary>The first instance time of the begin or end list that is after <paramref name="after"/> (or at it, unless strict).</summary>
    public double Instance(bool begin, double after, bool strict)
    {
        double best = double.PositiveInfinity;
        void Take(double t)
        {
            if (t < best && (strict ? t > after : t >= after))
            {
                best = t;
            }
        }

        foreach (SmilSyntax.Condition c in begin ? Begins : Ends ?? [])
        {
            if (c.Kind == SmilSyntax.ConditionKind.Offset)
            {
                Take(c.Offset);
            }
        }

        foreach (double t in begin ? BeginTimes : EndTimes)
        {
            Take(t);
        }

        foreach (KeyValuePair<(bool Begin, int Condition, long Source), double> s in Synced)
        {
            if (s.Key.Begin == begin)
            {
                Take(s.Value);
            }
        }

        return best;
    }

    // An end list with a condition that can still resolve leaves an interval open when no end time is known yet.
    private bool EndMayResolve()
    {
        foreach (SmilSyntax.Condition c in Ends!)
        {
            if (c.Kind != SmilSyntax.ConditionKind.Offset)
            {
                return true;
            }
        }

        return EndTimes.Count == 0 && Ends.Count == 0;
    }

    // SMIL Animation 3.3 "active duration": the repeated simple duration, cut by end and held between min and max.
    private double ActiveDuration(double endSpan)
    {
        bool repeats = !double.IsNaN(RepeatCount), lasts = !double.IsNaN(RepeatDur);
        double intrinsic = Simple;
        if (repeats || lasts)
        {
            intrinsic = Math.Min(repeats ? (Simple == 0 ? 0 : RepeatCount * Simple) : double.PositiveInfinity, lasts ? RepeatDur : double.PositiveInfinity);
            if (Simple == 0)
            {
                intrinsic = 0;
            }
        }

        // With an end and no duration of its own the end alone says how long it lasts.
        double preliminary = Ends is not null && !repeats && !lasts && double.IsPositiveInfinity(Simple) ? endSpan : Math.Min(intrinsic, endSpan);
        return Min > Max ? preliminary : Math.Min(Max, Math.Max(Min, preliminary));
    }

    private double EndFor(double begin, out bool fails)
    {
        fails = false;
        double span = double.PositiveInfinity;
        // endElement() ends an element that has no end attribute too.
        if (Ends is not null || EndTimes.Count > 0)
        {
            // An end at the time the previous interval ended closed that one and is not used again.
            double end = Instance(begin: false, begin, strict: Previous is { } p && p.End == begin);
            if (double.IsPositiveInfinity(end))
            {
                fails = Ends is not null && !EndMayResolve();
            }
            else
            {
                span = end - begin;
            }
        }

        double result = begin + ActiveDuration(span);
        if (Restart == SmilRestart.Always)
        {
            result = Math.Min(result, Instance(begin: true, begin, strict: true));
        }

        return result;
    }

    /// <summary>The interval that follows the previous one (SMIL Animation 3.6.8 "interval timing"), or null when there is none yet.</summary>
    public SmilInterval? Next(int serial)
    {
        if (Previous is not null && Restart == SmilRestart.Never)
        {
            return null;
        }

        double after = Previous?.End ?? double.NegativeInfinity;
        bool strict = Previous is { } p && p.End == p.Begin;
        for (int guard = 0; guard < MaxInstances; guard++)
        {
            double begin = Instance(begin: true, after, strict);
            if (double.IsPositiveInfinity(begin))
            {
                return null;
            }

            double end = EndFor(begin, out bool fails);
            if (fails)
            {
                return null;
            }

            // An interval that is over before the document starts never happens.
            if (Previous is not null || end > 0 || (end == 0 && begin == 0))
            {
                return new SmilInterval(begin, end, serial);
            }

            after = end;
            strict = end == begin;
        }

        return null;
    }

    /// <summary>The end of an interval that is running, worked out again after the lists changed.</summary>
    public double CurrentEnd(double begin)
    {
        double end = EndFor(begin, out bool fails);
        return fails ? Current?.End ?? end : end;
    }
}
