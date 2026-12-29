namespace OneRender.Animation.Smil;

internal enum SmilEventKind : byte
{
    Begin,
    End,
    Repeat,
}

internal readonly record struct SmilEvent(SmilElement Element, SmilEventKind Kind, int Iteration);

/// <summary>
/// The time container of one outermost <c>svg</c> element (SVG Animations 2, "the time container"): its document time, and the
/// intervals of its animation elements up to that time. The state at a time depends only on the elements and on the instance times
/// script and events gave them, so going back runs the timeline again from its start.
/// </summary>
internal sealed class SmilTimeline
{
    // Most interval boundaries one advance walks through, and most elements one change is carried to through syncbases. A document
    // whose intervals chain on each other without end stops here and goes on with the next advance.
    private const int MaxSteps = 10000;
    private const int MaxSyncSteps = 4096;

    public List<SmilElement> Elements { get; } = [];

    private readonly Dictionary<string, List<(SmilElement Element, bool Begin, int Index)>> _syncs = new(StringComparer.Ordinal);
    private readonly Dictionary<SmilElement, string> _ids = [];
    private readonly Queue<SmilElement> _changed = new();
    private int _serial;

    /// <summary>The document time the intervals have been worked out up to, in seconds.</summary>
    public double Time { get; private set; }

    public bool Paused;
    public double PausedAt;

    /// <summary>The host time, in seconds, at which the document time is zero while the timeline runs.</summary>
    public double Origin;

    public List<SmilEvent> Events { get; } = [];

    public double DocumentTime(double host) => Paused ? PausedAt : Math.Max(0, host - Origin);

    // Set by a seek: the next advance raises no events for what it skips over, only for what differs where it lands.
    private bool _sought;

    // The document time of the last seek, or -1: the document begins there when it was sought before it began.
    private double _seekedTo = -1;

    public void Seek(double seconds, double host)
    {
        _sought = true;
        _seekedTo = seconds;
        if (Paused)
        {
            PausedAt = seconds;
        }
        else
        {
            Origin = host - seconds;
        }
    }

    public void Pause(double host)
    {
        if (!Paused)
        {
            PausedAt = DocumentTime(host);
            Paused = true;
        }
    }

    public void Unpause(double host)
    {
        if (Paused)
        {
            Paused = false;
            Origin = host - PausedAt;
        }
    }

    /// <summary>
    /// Takes in the elements after the document or their attributes changed. Elements in <paramref name="fresh"/> are new or have other
    /// timing than before and begin over; the rest keep their state.
    /// </summary>
    public void Link(IReadOnlyDictionary<string, SmilElement> byId, IReadOnlyCollection<SmilElement> fresh)
    {
        _syncs.Clear();
        _ids.Clear();
        foreach (KeyValuePair<string, SmilElement> pair in byId)
        {
            _ids[pair.Value] = pair.Key;
        }

        foreach (SmilElement e in Elements)
        {
            AddSyncs(e, begin: true, e.Begins);
            AddSyncs(e, begin: false, e.Ends);
        }

        if (fresh.Count == 0)
        {
            return;
        }

        foreach (SmilElement e in fresh)
        {
            e.Reset();
            e.Since = Time;
        }

        // What others already know reaches the new ones, then they are resolved and tell theirs.
        foreach (SmilElement e in Elements)
        {
            if (e.Current is not null || e.Previous is not null)
            {
                Publish(e);
            }
        }

        foreach (SmilElement e in fresh)
        {
            _changed.Enqueue(e);
        }

        Settle();
    }

    private void AddSyncs(SmilElement e, bool begin, List<SmilSyntax.Condition>? list)
    {
        for (int i = 0; list is not null && i < list.Count; i++)
        {
            SmilSyntax.Condition c = list[i];
            if (c.Kind is SmilSyntax.ConditionKind.SyncBegin or SmilSyntax.ConditionKind.SyncEnd or SmilSyntax.ConditionKind.Repeat)
            {
                if (!_syncs.TryGetValue(c.Id!, out List<(SmilElement, bool, int)>? dependents))
                {
                    _syncs[c.Id!] = dependents = [];
                }

                dependents.Add((e, begin, i));
            }
        }
    }

    /// <summary>Gives an element an instance time from script or an event.</summary>
    public void AddInstance(SmilElement e, bool begin, double time)
    {
        SmilElement.Add(begin ? e.BeginTimes : e.EndTimes, time);
        _changed.Enqueue(e);
        Settle();
    }

    private void Settle()
    {
        for (int step = 0; step < MaxSyncSteps && _changed.Count > 0; step++)
        {
            Evaluate(_changed.Dequeue());
        }

        _changed.Clear();
    }

    private void Evaluate(SmilElement e)
    {
        SmilInterval? before = e.Current;
        if (e.Active && before is { } running)
        {
            e.Current = running with { End = e.CurrentEnd(running.Begin) };
        }
        else
        {
            SmilInterval? next = e.Next(before?.Serial ?? ++_serial);
            e.Current = next;
        }

        if (e.Current != before)
        {
            Publish(e, before);
        }
    }

    // SMIL Animation 3.6.8 "syncbase": the begin and end of an interval are instance times of the elements that wait on them, and they
    // move with it.
    private void Publish(SmilElement source, SmilInterval? replaced = null)
    {
        if (!_ids.TryGetValue(source, out string? id) || !_syncs.TryGetValue(id, out List<(SmilElement Element, bool Begin, int Index)>? dependents))
        {
            return;
        }

        SmilInterval? current = source.Current ?? source.Previous;
        foreach ((SmilElement element, bool begin, int index) in dependents)
        {
            SmilSyntax.Condition c = (begin ? element.Begins : element.Ends!)[index];
            bool changed = false;
            if (source.Current is null && replaced is { } gone && gone.Serial != source.Previous?.Serial)
            {
                changed |= element.Synced.Remove((begin, index, Identity(source, gone.Serial)));
            }

            if (current is { } interval)
            {
                double time = c.Kind switch
                {
                    SmilSyntax.ConditionKind.SyncBegin => interval.Begin,
                    SmilSyntax.ConditionKind.SyncEnd => interval.End,
                    // The n-th repeat happens only when the interval lasts that long.
                    _ => source.Simple * c.Iteration < interval.End - interval.Begin ? interval.Begin + (source.Simple * c.Iteration) : double.PositiveInfinity,
                } + c.Offset;
                (bool, int, long) key = (begin, index, Identity(source, interval.Serial));
                bool had = element.Synced.TryGetValue(key, out double old);
                if (double.IsFinite(time))
                {
                    if ((!had && element.Synced.Count < SmilElement.MaxInstances) || (had && old != time))
                    {
                        element.Synced[key] = time;
                        changed = true;
                    }
                }
                else if (had)
                {
                    element.Synced.Remove(key);
                    changed = true;
                }
            }

            if (changed && _changed.Count < MaxSyncSteps)
            {
                _changed.Enqueue(element);
            }
        }
    }

    private static long Identity(SmilElement source, int serial) => unchecked(((long)source.Key * 1_000_003) + serial);

    /// <summary>A seek whose events have not been worked out yet.</summary>
    public bool Sought => _sought;

    /// <summary>
    /// The document has begun. A timeline sought before that goes on from where it was put; any other starts from the beginning,
    /// without the events not yet taken.
    /// </summary>
    public void Restart()
    {
        if (_seekedTo >= 0)
        {
            if (!Paused)
            {
                Origin -= _seekedTo;
            }

            _seekedTo = -1;
            return;
        }

        Events.Clear();

        // Times script gave before the document began are offsets from its beginning.
        foreach (SmilElement e in Elements)
        {
            for (int i = 0; i < e.BeginTimes.Count; i++)
            {
                e.BeginTimes[i] = Math.Max(0, e.BeginTimes[i] - Time);
            }

            for (int i = 0; i < e.EndTimes.Count; i++)
            {
                e.EndTimes[i] = Math.Max(0, e.EndTimes[i] - Time);
            }
        }

        Time = 0;
        Rerun();
    }

    private void Rerun()
    {
        foreach (SmilElement e in Elements)
        {
            e.Reset();
        }

        foreach (SmilElement e in Elements)
        {
            _changed.Enqueue(e);
        }

        Settle();
    }

    /// <summary>
    /// Runs the intervals up to <paramref name="time"/>; a time before the last one starts over. After a seek the events are those of
    /// the difference between the two times (SMIL Animation 3.6.6, "hyperlinks and seeking"): an end for an interval that is no longer
    /// running and a begin for one that now is, nothing for those passed over.
    /// </summary>
    public void AdvanceTo(double time)
    {
        if (!_sought)
        {
            Run(time);
            return;
        }

        _sought = false;
        var running = new double?[Elements.Count];
        for (int i = 0; i < running.Length; i++)
        {
            running[i] = Elements[i] is { Active: true, Current: { } now } ? now.Begin : null;
        }

        int kept = Events.Count;
        Run(time);
        Events.RemoveRange(kept, Events.Count - kept);
        for (int i = 0; i < running.Length; i++)
        {
            double? begin = Elements[i] is { Active: true, Current: { } now } ? now.Begin : null;
            if (begin == running[i])
            {
                continue;
            }

            if (running[i] is not null)
            {
                Events.Add(new SmilEvent(Elements[i], SmilEventKind.End, 0));
            }

            if (begin is not null)
            {
                Events.Add(new SmilEvent(Elements[i], SmilEventKind.Begin, 0));
            }
        }
    }

    private void Run(double time)
    {
        if (time < Time)
        {
            Rerun();
        }

        Time = time;
        for (int step = 0; step < MaxSteps; step++)
        {
            // The earliest boundary not yet crossed; at one time intervals end before others begin, then document order.
            SmilElement? first = null;
            double at = double.PositiveInfinity;
            foreach (SmilElement e in Elements)
            {
                if (e.Current is not { } interval)
                {
                    continue;
                }

                double boundary = e.Active ? interval.End : interval.Begin;
                if (boundary <= time && !double.IsPositiveInfinity(boundary)
                    && (first is null || boundary < at || (boundary == at && e.Active && !first.Active)))
                {
                    first = e;
                    at = boundary;
                }
            }

            if (first is null)
            {
                break;
            }

            if (!first.Active)
            {
                first.Active = true;
                first.Iteration = 0;
                Events.Add(new SmilEvent(first, SmilEventKind.Begin, 0));
            }
            else
            {
                Events.Add(new SmilEvent(first, SmilEventKind.End, 0));
                first.Previous = first.Current;
                first.Active = false;
                first.Current = first.Next(++_serial);
                if (first.Current is not null)
                {
                    Publish(first);
                    Settle();
                }
            }
        }

        foreach (SmilElement e in Elements)
        {
            if (e.Active && e.Current is { } interval && e.Simple > 0 && !double.IsPositiveInfinity(e.Simple))
            {
                int iteration = (int)Math.Min(int.MaxValue, Math.Floor((time - interval.Begin) / e.Simple));
                if (iteration > e.Iteration)
                {
                    e.Iteration = iteration;
                    if (interval.Begin + (iteration * e.Simple) > e.Since)
                    {
                        Events.Add(new SmilEvent(e, SmilEventKind.Repeat, iteration));
                    }
                }
            }
        }
    }

    /// <summary>True while time passing can change what is shown or fire an event.</summary>
    public bool IsRunning()
    {
        if (Paused)
        {
            return false;
        }

        foreach (SmilElement e in Elements)
        {
            if (e.Current is { } interval
                && (!e.Active || !double.IsPositiveInfinity(interval.End) || (e.Kind != SmilKind.Set && !double.IsPositiveInfinity(e.Simple))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// What an element shows at the timeline's time: how far through its simple duration it is and which repeat that is. False when it
    /// has no effect.
    /// </summary>
    public bool TrySample(SmilElement e, out double progress, out int iteration, out double begin)
    {
        double active;
        bool frozen = false;
        if (e.Active && e.Current is { } running)
        {
            active = Time - running.Begin;
            begin = running.Begin;
        }
        else if (e.Freeze && e.Previous is { } ended)
        {
            active = ended.End - ended.Begin;
            begin = ended.Begin;
            frozen = true;
        }
        else
        {
            progress = 0;
            iteration = 0;
            begin = 0;
            return false;
        }

        progress = 0;
        iteration = 0;
        if (e.Simple > 0 && !double.IsPositiveInfinity(e.Simple))
        {
            double turns = Math.Max(0, active / e.Simple);
            if (Math.Abs(turns - Math.Round(turns)) < 1e-9)
            {
                turns = Math.Round(turns);
            }

            double whole = Math.Floor(turns);
            progress = turns - whole;

            // A frozen value at the end of a repeat is the end of that repeat, not the start of the next.
            if (frozen && progress == 0 && whole > 0)
            {
                whole--;
                progress = 1;
            }

            iteration = (int)Math.Min(int.MaxValue, whole);
        }

        return true;
    }
}
