using OneRender.Interaction;
using OneRender.Style;

namespace OneRender.Animation;

/// <summary>Turns the script API's keyframes and timing into what the controller samples (Web Animations 1 §6.5 and §6.6).</summary>
internal static class ScriptEffects
{
    /// <summary>Most keyframes one effect keeps.</summary>
    public const int MaxKeyframes = 1024;

    /// <summary>Most property values one keyframe keeps.</summary>
    public const int MaxValuesPerKeyframe = 256;

    /// <summary>
    /// The "processing a keyframes argument" steps for keyframes already in property/value form: offsets must lie in 0 to 1 and not
    /// decrease among those that are set; missing offsets are filled in evenly between their neighbours (the first one is 0 and the last 1
    /// when missing, a lone keyframe is at 1); easings must parse.
    /// </summary>
    /// <exception cref="ArgumentException">An offset is out of range or out of order, an easing does not parse, or a limit is exceeded.</exception>
    public static ScriptKeyframe[] Prepare(IReadOnlyList<AnimationKeyframe> input, out AnimationKeyframe[] clones)
    {
        if (input.Count > MaxKeyframes)
        {
            throw new ArgumentException("An effect takes at most " + MaxKeyframes + " keyframes.", nameof(input));
        }

        int n = input.Count;
        var offsets = new double[n];
        var ranges = new (TimelineRangeName Range, double Percent)[n];
        var plain = new List<int>(n);
        double lastSet = 0;
        for (int i = 0; i < n; i++)
        {
            AnimationKeyframe k = input[i] ?? throw new ArgumentException("A keyframe is null.", nameof(input));
            if (k.Values.Count > MaxValuesPerKeyframe)
            {
                throw new ArgumentException("A keyframe takes at most " + MaxValuesPerKeyframe + " values.", nameof(input));
            }

            if (k.TimelineOffset is { } timeline)
            {
                if (k.Offset is not null || !AnimationController.TryRangeOffset(timeline, out TimelineRangeName range, out double percent))
                {
                    throw new ArgumentException("A timeline offset is a range name and a percentage, on a keyframe with no other offset.", nameof(input));
                }

                ranges[i] = (range, percent);
                offsets[i] = double.NaN;
                continue;
            }

            plain.Add(i);
            if (k.Offset is { } o)
            {
                if (!(o >= 0 && o <= 1))
                {
                    throw new ArgumentException("Keyframe offsets must be between 0 and 1.", nameof(input));
                }

                if (o < lastSet)
                {
                    throw new ArgumentException("Keyframe offsets must not decrease.", nameof(input));
                }

                lastSet = o;
                offsets[i] = o;
            }
            else
            {
                offsets[i] = double.NaN;
            }
        }

        // Keyframes on a timeline range take no part in filling the missing offsets of the others.
        int m = plain.Count;
        if (m > 0)
        {
            if (double.IsNaN(offsets[plain[0]]) && m > 1)
            {
                offsets[plain[0]] = 0;
            }

            if (double.IsNaN(offsets[plain[m - 1]]))
            {
                offsets[plain[m - 1]] = 1;
            }

            int i = 1;
            while (i < m)
            {
                if (!double.IsNaN(offsets[plain[i]]))
                {
                    i++;
                    continue;
                }

                int start = i - 1;
                int end = i;
                while (double.IsNaN(offsets[plain[end]]))
                {
                    end++;
                }

                for (int j = start + 1; j < end; j++)
                {
                    offsets[plain[j]] = offsets[plain[start]] + ((offsets[plain[end]] - offsets[plain[start]]) * (j - start) / (end - start));
                }

                i = end + 1;
            }
        }

        var frames = new ScriptKeyframe[n];
        clones = new AnimationKeyframe[n];
        for (int i = 0; i < n; i++)
        {
            AnimationKeyframe k = input[i];
            EasingFunction? easing = null;
            if (k.Easing is { } text)
            {
                easing = StyleComputer.ParseEasing(text) ?? throw new ArgumentException("The easing '" + text + "' does not parse.", nameof(input));
            }

            var f = new ScriptKeyframe { Offset = offsets[i], Range = ranges[i], Easing = easing, Composite = k.Composite };
            foreach (KeyValuePair<string, string> v in k.Values)
            {
                // The properties only SVG elements have are kept as text, as custom properties are.
                if (v.Key.StartsWith("--", StringComparison.Ordinal) || (SvgValues.IsName(v.Key) && !Properties.TryGet(v.Key, out _)))
                {
                    if (v.Value.Length <= StyleComputer.MaxValueLength)
                    {
                        f.Custom.Add(v);
                    }
                }
                // A value with var() is written again for the element, and so is a flow-relative property.
                else if (LogicalProperties.IsLogical(v.Key) || v.Value.Contains("var(", StringComparison.OrdinalIgnoreCase))
                {
                    f.Written ??= NotCustom(k);
                    f.ContextBound |= AnimationController.DependsOnContext(v.Key, v.Value) || v.Value.Contains("var(", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    // CSS Inline 3 §4: baseline-shift shares its computed value with vertical-align, which is what animates.
                    string name = v.Key == "baseline-shift" ? "vertical-align" : v.Key;
                    f.ContextBound |= AnimationController.DependsOnContext(name, v.Value);
                    f.Declaration.TrySet(name, Declared(name, v.Value));
                }
            }

            frames[i] = f;
            AnimationKeyframe c = k.Clone();
            c.ComputedOffset = offsets[i];
            clones[i] = c;
        }

        return frames;
    }

    /// <summary>
    /// A keyframe that names a property sets it, <c>unset</c> too (Web Animations 1 section 5.3.3): spelled as what it stands for, so that
    /// it is not taken for a property the keyframe leaves out.
    /// </summary>
    public static string Declared(string property, string value)
    {
        if (!value.AsSpan().Trim().Equals("unset", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (Properties.TryGet(property, out PropertyId id))
        {
            return Properties.IsInherited(id) ? "inherit" : "initial";
        }

        // The position shorthands, whose longhands are not inherited.
        return property is "background-position" or "mask-position" ? "initial" : value;
    }

    private static List<KeyValuePair<string, string>> NotCustom(AnimationKeyframe k)
    {
        var values = new List<KeyValuePair<string, string>>();
        foreach (KeyValuePair<string, string> v in k.Values)
        {
            if (!v.Key.StartsWith("--", StringComparison.Ordinal))
            {
                values.Add(v);
            }
        }

        return values;
    }

    /// <summary>Validates <paramref name="timing"/> and writes it into the effect, clamping times to the engine's range.</summary>
    /// <exception cref="ArgumentException">A value is out of range.</exception>
    public static void ApplyTiming(AnimationInstance a, AnimationTiming timing)
    {
        if (double.IsNaN(timing.Iterations) || timing.Iterations < 0)
        {
            throw new ArgumentException("Iterations must be 0 or more.", nameof(timing));
        }

        if (double.IsNaN(timing.IterationStart) || timing.IterationStart < 0 || double.IsInfinity(timing.IterationStart))
        {
            throw new ArgumentException("Iteration start must be a finite number, 0 or more.", nameof(timing));
        }

        if (!double.IsNaN(timing.Duration) && timing.Duration < 0)
        {
            throw new ArgumentException("Duration must be 0 or more, or NaN for auto.", nameof(timing));
        }

        if (!double.IsFinite(timing.Delay) || !double.IsFinite(timing.EndDelay))
        {
            throw new ArgumentException("Delays must be finite numbers.", nameof(timing));
        }

        string easingText = timing.Easing ?? throw new ArgumentException("The easing is null.", nameof(timing));
        EasingFunction easing = StyleComputer.ParseEasing(easingText) ?? throw new ArgumentException("The easing '" + easingText + "' does not parse.", nameof(timing));
        a.Delay = EffectTiming.ClampTime(timing.Delay);
        a.EndDelay = EffectTiming.ClampTime(timing.EndDelay);
        a.IterationStart = Math.Min(timing.IterationStart, EffectTiming.MaxIterations);
        a.Iterations = double.IsPositiveInfinity(timing.Iterations) ? timing.Iterations : Math.Min(timing.Iterations, EffectTiming.MaxIterations);
        a.DurationAuto = double.IsNaN(timing.Duration);
        a.Duration = a.DurationAuto ? 0 : double.IsPositiveInfinity(timing.Duration) ? timing.Duration : EffectTiming.ClampTime(timing.Duration);
        a.FillAuto = timing.Fill == AnimationFill.Auto;
        a.Fill = timing.Fill switch
        {
            AnimationFill.Forwards => AnimationFillKind.Forwards,
            AnimationFill.Backwards => AnimationFillKind.Backwards,
            AnimationFill.Both => AnimationFillKind.Both,
            _ => AnimationFillKind.None,
        };
        a.Direction = (AnimationDirectionKind)(byte)timing.Direction;
        a.EffectEasing = ReferenceEquals(easing, EasingFunction.Linear) || easing.Text == "linear" ? null : easing;
        a.EffectEasingText = easing.Text;
    }
}
