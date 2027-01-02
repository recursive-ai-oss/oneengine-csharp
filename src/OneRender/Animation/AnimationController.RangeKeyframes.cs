using System.Globalization;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

// Scroll-driven Animations 1, named timeline range keyframe selectors: a keyframe written on a range of the timeline (entry 25%) has no
// offset until the animation's timeline and attachment range place it, so the tracks are made again when that place moves.
internal sealed partial class AnimationController
{
    private static readonly string[] RangeSelectorNames = ["cover", "contain", "entry", "exit", "entry-crossing", "exit-crossing"];

    /// <summary>Reads a timeline offset such as <c>cover 25%</c>.</summary>
    internal static bool TryRangeOffset(ReadOnlySpan<char> text, out TimelineRangeName range, out double percent)
    {
        range = TimelineRangeName.Normal;
        percent = 0;
        text = text.Trim();
        int space = text.IndexOfAny(" \t\n\r\f");
        if (space <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> number = text[(space + 1)..].Trim();
        if (number.Length < 2 || number[^1] != '%'
            || !double.TryParse(number[..^1], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out percent)
            || !double.IsFinite(percent))
        {
            return false;
        }

        return TryRangeName(text[..space], out range);
    }

    internal static bool TryRangeName(ReadOnlySpan<char> text, out TimelineRangeName range)
    {
        for (int i = 0; i < RangeSelectorNames.Length; i++)
        {
            if (text.Equals(RangeSelectorNames[i], StringComparison.OrdinalIgnoreCase))
            {
                range = (TimelineRangeName)((int)TimelineRangeName.Cover + i);
                return true;
            }
        }

        range = TimelineRangeName.Normal;
        return false;
    }

    /// <summary>A range offset as CSS writes it.</summary>
    internal static string RangeOffsetText(TimelineRangeName range, double percent) =>
        RangeSelectorNames[(int)range - (int)TimelineRangeName.Cover] + " " + percent.ToString(CultureInfo.InvariantCulture) + "%";

    /// <summary>A keyframe of an <c>@keyframes</c> rule as <c>getKeyframes()</c> reports it.</summary>
    internal static AnimationKeyframe ReportedKeyframe(ResolvedKeyframe frame)
    {
        // CSS Animations 2 section 4: the easing in its serialized form.
        var k = new AnimationKeyframe
        {
            Offset = frame.RangeName is null ? frame.Offset : null,
            ComputedOffset = frame.RangeName is null ? frame.Offset : double.NaN,
            Easing = StyleComputer.ParseEasing(frame.TimingFunction)?.Text ?? frame.TimingFunction,
            Composite = frame.Composition is null ? null : ParseComposite(frame.Composition),
        };
        if (frame.RangeName is { } range)
        {
            k.TimelineOffset = range + " " + (frame.Offset * 100).ToString(CultureInfo.InvariantCulture) + "%";
        }

        foreach (KeyframeValue v in frame.Values)
        {
            k.Set(v.Property, v.Value);
        }

        foreach (KeyframeValue v in frame.CustomValues)
        {
            k.Set(v.Property, v.Value);
        }

        return k;
    }

    // A place worked out from rounded timeline percentages, without the digits that only say how they were rounded.
    internal static double ReportedOffset(double offset) => Math.Round(offset, 7);

    // The keyframes written on ranges follow the others, by where the timeline puts them when it puts them all, else in rule order. The
    // keyframes added at 0 and 1 hold what no keyframe at or beyond that end sets; one the timeline never placed counts for nothing.
    internal void AddRangeKeyframes(AnimationInstance a, ResolvedKeyframes css, List<AnimationKeyframe> result)
    {
        KeyframePlan? plan = a.Ranged;
        // Only the blocks that are animated are reported, so the answer does not grow with the size of the rule.
        int first = css.Keyframes.Count, count = Math.Clamp(MaxKeyframes - first, 0, css.RangeKeyframes.Count);
        if (plan is null || plan.Offsets.Length != first + count)
        {
            for (int i = 0; i < count; i++)
            {
                result.Add(ReportedKeyframe(css.RangeKeyframes[i]));
            }

            return;
        }

        AddEnd(0);
        AddEnd(1);
        var order = new int[count];
        bool placed = true;
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
            placed &= !double.IsNaN(plan.Offsets[first + i]);
        }

        if (placed)
        {
            Array.Sort(order, (x, y) => plan.Offsets[first + x].CompareTo(plan.Offsets[first + y]) is var c && c != 0 ? c : x.CompareTo(y));
        }

        foreach (int i in order)
        {
            AnimationKeyframe k = ReportedKeyframe(css.RangeKeyframes[i]);
            k.ComputedOffset = ReportedOffset(plan.Offsets[first + i]);
            k.IsAttachmentRangeEmpty = plan.ZeroLength;
            result.Add(k);
        }

        void AddEnd(double end)
        {
            bool Reaches(double at) => end == 0 ? at <= 0 : at >= 1;
            var reached = new HashSet<string>(StringComparer.Ordinal);
            var missing = new List<string>();
            for (int i = 0; i < count; i++)
            {
                if (double.IsNaN(plan.Known[first + i]))
                {
                    continue;
                }

                foreach (KeyframeValue v in css.RangeKeyframes[i].Values)
                {
                    if (Reaches(plan.Known[first + i]))
                    {
                        reached.Add(v.Property);
                    }

                    missing.Add(v.Property);
                }
            }

            ResolvedKeyframe? added = null;
            foreach (ResolvedKeyframe frame in css.Keyframes)
            {
                if (frame.Offset != end)
                {
                    continue;
                }

                if (frame.IsImplicit)
                {
                    added = frame;
                    continue;
                }

                foreach (KeyframeValue v in frame.Values)
                {
                    reached.Add(v.Property);
                }
            }

            var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyframeValue v in added?.Values ?? [])
            {
                values[v.Property] = v.Value;
            }

            ComputedStyle? cascade = _tree is not null && NodeOfKey(a.Key) is >= 0 and int node ? CascadeStyleOf(_tree, node) : null;
            foreach (string name in missing)
            {
                if (!values.ContainsKey(name) && cascade is not null)
                {
                    values[name] = cascade.GetComputedValue(name);
                }
            }

            foreach (string name in reached)
            {
                values.Remove(name);
            }

            // The keyframe the rule's plain offsets added is the one to change; nothing else reports an implicit one.
            int at = -1;
            for (int i = 0; i < result.Count; i++)
            {
                if (result[i].Offset == end && result[i].Composite == AnimationComposite.Replace && added is not null)
                {
                    at = i;
                }
            }

            if (at >= 0)
            {
                result.RemoveAt(at);
            }

            if (values.Count == 0)
            {
                return;
            }

            var k = new AnimationKeyframe { Offset = end, ComputedOffset = end, Easing = StyleComputer.ParseEasing(css.TimingFunction)?.Text ?? css.TimingFunction, Composite = AnimationComposite.Replace };
            foreach (KeyValuePair<string, string> v in values)
            {
                k.Set(v.Key, v.Value);
            }

            int where = 0;
            while (where < result.Count && (result[where].Offset < end || (end == 1 && result[where].Offset == end)))
            {
                where++;
            }

            result.Insert(where, k);
        }
    }

    // Lays each property's keyframes out by offset. A property with nothing at or before 0, or at or after 1, takes the element's own value there.
    private static void BuildTracks(AnimationInstance inst, KeyframePlan plan)
    {
        int count = plan.Offsets.Length, pc = Properties.Count;
        int[] order = new int[count];
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
        }

        if (plan.Ranged)
        {
            // By offset, and in keyframe order among equal offsets; those the timeline cannot place sort first and are passed over.
            double[] at = plan.Offsets;
            Array.Sort(order, (x, y) => at[x].CompareTo(at[y]) is var c && c != 0 ? c : x.CompareTo(y));
        }

        var tracks = new List<PropertyTrack>();
        var offsets = new List<double>(count + 2);
        var idx = new List<int>(count + 2);
        var eas = new List<EasingFunction?>(count + 2);
        var comps = new List<AnimationComposite>(count + 2);
        MotionLevel level = MotionLevel.Compositor;
        for (int p = 0; p < pc; p++)
        {
            var id = (PropertyId)p;
            if (plan.Skip[p])
            {
                continue;
            }

            // A keyframe added at an end gives way to a range keyframe that reaches that end.
            bool before = false, after = false;
            if (plan.Ranged)
            {
                for (int b = 0; b < count; b++)
                {
                    if (plan.Selectors[b].Range != TimelineRangeName.Normal && plan.Declared[(b * pc) + p])
                    {
                        before |= plan.Offsets[b] <= 0;
                        after |= plan.Offsets[b] >= 1;
                    }
                }
            }

            offsets.Clear();
            idx.Clear();
            eas.Clear();
            comps.Clear();
            foreach (int b in order)
            {
                if (!plan.Declared[(b * pc) + p] || double.IsNaN(plan.Offsets[b])
                    || (plan.Implicit[b] && (plan.Offsets[b] == 0 ? before : after)))
                {
                    continue;
                }

                offsets.Add(plan.Offsets[b]);
                idx.Add(plan.Explicit[(b * pc) + p] ? b : -1);
                eas.Add(plan.Easings[b]);
                comps.Add(plan.Composites[b]);
            }

            if (offsets.Count == 0)
            {
                continue;
            }

            if (offsets[0] > 0)
            {
                offsets.Insert(0, 0);
                idx.Insert(0, -1);
                eas.Insert(0, null);
                comps.Insert(0, plan.EdgeComposite);
            }

            if (offsets[^1] < 1)
            {
                offsets.Add(1);
                idx.Add(-1);
                eas.Add(null);
                comps.Add(plan.EdgeComposite);
            }

            bool anyComposite = false;
            foreach (AnimationComposite c in comps)
            {
                anyComposite |= c != AnimationComposite.Replace;
            }

            tracks.Add(new PropertyTrack { Property = id, Offsets = offsets.ToArray(), Values = idx.ToArray(), Easings = eas.ToArray(), Composites = anyComposite ? comps.ToArray() : null });
            MotionLevel l = LevelOf(id);
            if (l > level)
            {
                level = l;
            }
        }

        inst.Tracks = tracks.ToArray();
        inst.Level = level;
    }

    // Keeps the places a timeline has given when an animation's keyframes are computed again.
    private static void KeepPlaces(KeyframePlan? was, KeyframePlan plan)
    {
        if (was is not null && was.Selectors.AsSpan().SequenceEqual(plan.Selectors))
        {
            was.Offsets.CopyTo(plan.Offsets, 0);
            was.Known.CopyTo(plan.Known, 0);
        }
    }

    // Puts the range keyframes where the timeline has them now; out of reach without one, or when the attachment range has no length.
    internal bool PlaceRangeKeyframes(ElementEffects? e, AnimationInstance a, ProgressTimeline? timeline, double start, double end)
    {
        if (a.Ranged is not { } plan)
        {
            return false;
        }

        bool active = timeline is { Active: true }, moved = false;
        double length = end - start;
        plan.ZeroLength = active && length <= 0;
        for (int i = 0; i < plan.Offsets.Length; i++)
        {
            (TimelineRangeName range, double percent) = plan.Selectors[i];
            if (range == TimelineRangeName.Normal)
            {
                continue;
            }

            double at = double.NaN;
            if (active && length > 0)
            {
                var edge = new TimelineRangeEdge(range, Length.FromPercent(percent));
                at = (timeline!.Resolve(in edge, start: true) - start) / length;
            }

            // An inactive timeline keeps what getKeyframes() knows about the ends; no timeline at all does not.
            if (active || timeline is null)
            {
                plan.Known[i] = at;
            }

            if (!(Math.Abs(at - plan.Offsets[i]) <= 1e-9 || (double.IsNaN(at) && double.IsNaN(plan.Offsets[i]))))
            {
                plan.Offsets[i] = at;
                moved = true;
            }
        }

        if (!moved)
        {
            return false;
        }

        BuildTracks(a, plan);
        a.Compositor = a.Level == MotionLevel.Compositor && a.CustomTracks.Length == 0;
        a.Retracked = true;
        a.LastProgress = double.NaN;

        // A script's animation has no home: its element's effect list is found by key.
        if (e is null && _effects.TryGetValue(a.Key, out ElementEffects? held) && held.Animations.Contains(a))
        {
            e = held;
        }

        if (e is { HasRow: true } && _tree is not null && NodeOfKey(e.Key) is >= 0 and int node)
        {
            EffectsMayChange();
            RefreshElement(e, node);
            _opsLevel = MotionLevel.Layout;
        }

        return true;
    }
}

/// <summary>The keyframes of an animation as its tracks are made from them, kept when some are written on a timeline range.</summary>
internal sealed class KeyframePlan
{
    /// <summary>For each keyframe its range and percentage; <see cref="TimelineRangeName.Normal"/> for a plain offset.</summary>
    public required (TimelineRangeName Range, double Percent)[] Selectors;

    /// <summary>Where each keyframe is; NaN for a range keyframe nothing places.</summary>
    public required double[] Offsets;

    /// <summary>Where the timeline last had each, which decides the keyframes <c>getKeyframes()</c> adds at the ends.</summary>
    public required double[] Known;

    public required bool[] Declared;
    public required bool[] Explicit;
    public required bool[] Implicit;
    public required bool[] Skip;
    public required EasingFunction?[] Easings;
    public required AnimationComposite[] Composites;
    public AnimationComposite EdgeComposite;
    public bool Ranged;

    /// <summary>The timeline is active and the attachment range on it has no length.</summary>
    public bool ZeroLength;
}
