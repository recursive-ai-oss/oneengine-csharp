using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

internal sealed partial class AnimationController
{
    // ------------------------------------------------------------------------------------------------------------ sampling

    // The values may also be those of SVG properties, which no var() reads.
    private static bool HasCustomName(Dictionary<string, string> values)
    {
        foreach (KeyValuePair<string, string> kv in values)
        {
            if (kv.Key[0] == '-')
            {
                return true;
            }
        }

        return false;
    }

    private static MotionLevel LevelOf(PropertyId id)
    {
        switch (id)
        {
            case PropertyId.Transform:
            case PropertyId.Translate:
            case PropertyId.Rotate:
            case PropertyId.Scale:
            case PropertyId.Opacity:
            case PropertyId.TransformOrigin:
            case PropertyId.OffsetPath:
            case PropertyId.OffsetDistance:
            case PropertyId.OffsetPosition:
            case PropertyId.OffsetAnchor:
            case PropertyId.OffsetRotate:
                return MotionLevel.Compositor;
            case PropertyId.Color:
            case PropertyId.BackgroundColor:
            case PropertyId.BorderTopColor:
            case PropertyId.BorderRightColor:
            case PropertyId.BorderBottomColor:
            case PropertyId.BorderLeftColor:
            case PropertyId.OutlineColor:
            case PropertyId.OutlineWidth:
            case PropertyId.OutlineOffset:
            case PropertyId.TextDecorationColor:
            case PropertyId.ColumnRuleColor:
            case PropertyId.RowRuleColor:
            case PropertyId.BoxShadow:
            case PropertyId.TextShadow:
            case PropertyId.Filter:
            case PropertyId.BackdropFilter:
            case PropertyId.ClipPath:
            case PropertyId.Visibility:
            case PropertyId.BorderTopLeftRadius:
            case PropertyId.BorderTopRightRadius:
            case PropertyId.BorderBottomRightRadius:
            case PropertyId.BorderBottomLeftRadius:
            case PropertyId.ObjectPosition:
            case PropertyId.BackgroundImage:
            case PropertyId.BackgroundPositionX:
            case PropertyId.BackgroundPositionY:
            case PropertyId.BackgroundSize:
            case PropertyId.BackgroundRepeat:
            case PropertyId.MixBlendMode:
            case PropertyId.PointerEvents:
                return MotionLevel.Paint;
            default:
                return MotionLevel.Layout;
        }
    }

    private static bool IsTransformProperty(PropertyId id) => id is PropertyId.Transform or PropertyId.Translate or PropertyId.Rotate or PropertyId.Scale or PropertyId.TransformOrigin
        or PropertyId.OffsetPath or PropertyId.OffsetDistance or PropertyId.OffsetPosition or PropertyId.OffsetAnchor or PropertyId.OffsetRotate;

    private void RebuildTouched(ElementEffects e)
    {
        _propStampValue++;
        var list = new List<PropertyId>(8);
        void Add(PropertyId p)
        {
            if (_propStamp[(int)p] != _propStampValue)
            {
                _propStamp[(int)p] = _propStampValue;
                list.Add(p);
            }
        }

        foreach (TransitionInstance t in e.Transitions)
        {
            if (t.CustomName is null)
            {
                Add(t.Property);
            }

            if (t.Override is { } replaced)
            {
                foreach (PropertyTrack track in replaced.Tracks)
                {
                    Add(track.Property);
                }
            }
        }

        foreach (AnimationInstance a in e.Animations)
        {
            foreach (PropertyTrack track in a.Tracks)
            {
                Add(track.Property);
            }
        }

        e.Touched = list.ToArray();
    }

    private static (bool Transform, bool Opacity) FlagsOf(ElementEffects e)
    {
        bool tr = false, op = false;
        foreach (PropertyId p in e.Touched)
        {
            tr |= p is PropertyId.Transform or PropertyId.Translate or PropertyId.Rotate or PropertyId.Scale
                or PropertyId.OffsetPath or PropertyId.OffsetDistance or PropertyId.OffsetPosition or PropertyId.OffsetAnchor or PropertyId.OffsetRotate;
            op |= p == PropertyId.Opacity;
        }

        return (tr, op);
    }

    /// <summary>Writes the animated values at <paramref name="now"/> into the element's row and queues the events that passed.</summary>
    private MotionLevel SampleElement(ElementEffects e, double now, bool initial)
    {
        StyleTable table = _table!;
        ref ComputedValues row = ref table.MutableRow(e.Row);
        MotionLevel level = initial ? MotionLevel.Layout : MotionLevel.None;
        e.CustomNow?.Clear();

        // An animation of display takes the element's boxes away and brings them back (CSS Display 4 section 2.7).
        DisplayType shown = row.Display;

        // Start from the cascaded value of every property an effect drives, then lay the effects over it in composite order.
        PropertyId[] touched = e.Touched;
        for (int i = 0; i < touched.Length; i++)
        {
            table.CopyProperty(touched[i], ref row, in e.Base);
        }

        (bool tr, bool op) = FlagsOf(e);
        if (row.AnimatesTransform != tr || row.AnimatesOpacity != op)
        {
            row.AnimatesTransform = tr;
            row.AnimatesOpacity = op;
            if (!initial && level < MotionLevel.Paint)
            {
                level = MotionLevel.Paint;
            }
        }

        if (ReferenceBoxes is { } boxes && boxes.TryGetSize(e.NodeIndex, out double rw, out double rh))
        {
            e.ReferenceWidth = rw;
            e.ReferenceHeight = rh;
        }

        var ctx = new InterpolationContext(e.ReferenceWidth, e.ReferenceHeight, e.Base.Color);
        bool structural = false;
        for (int i = 0; i < e.Transitions.Count; i++)
        {
            TransitionInstance t = e.Transitions[i];
            MotionLevel l = SampleTransition(table, e, t, now, ref row, in ctx, out bool done);
            if (l > level)
            {
                level = l;
            }

            // The same for a finished transition, whose box layout last saw where it started (see SampleAnimation).
            if (done && !e.Svg && (t.Override is { } replaced ? MovesOverflow(replaced) : t.CustomName is null && IsTransformProperty(t.Property)))
            {
                level = MotionLevel.Layout;
            }

            if (done)
            {
                e.Transitions.RemoveAt(i--);
                structural = true;
                if (t.Registered)
                {
                    Unregister(t);
                }
            }
        }

        for (int i = 0; i < e.Animations.Count; i++)
        {
            AnimationInstance a = e.Animations[i];
            MotionLevel l = SampleAnimation(table, e, a, now, ref row, in ctx);
            if (l > level)
            {
                level = l;
            }
        }

        HoldSlots(e, ref row, now);

        if (structural)
        {
            RebuildTouched(e);
            (bool tr2, bool op2) = FlagsOf(e);
            if (row.AnimatesTransform != tr2 || row.AnimatesOpacity != op2)
            {
                row.AnimatesTransform = tr2;
                row.AnimatesOpacity = op2;
                if (level < MotionLevel.Paint)
                {
                    level = MotionLevel.Paint;
                }
            }
        }

        // CSS UI 4: only the author origin takes a widget's native look away, so a background or border that an animation or a transition
        // brings leaves it as it was, drawn with its own colors.
        if (row.Control != Forms.ControlKind.None && row.Appearance != AppearanceKind.None && !row.AppearanceDisabled)
        {
            row.NativeFrame = e.Base.NativeFrame || DrivesFrame(e.Touched);
        }

        SampleDeferredCustomTracks(e);
        MotionLevel custom = ApplyCustomDependents(table, e, ref row);
        if (custom > level)
        {
            level = custom;
        }

        // Keyframes keep opacities outside 0 to 1 so that what is between them is right; the value shown is clamped.
        row.Opacity = Math.Clamp(row.Opacity, 0, 1);
        table.ResolveAnimatedWidths(ref row);
        _structureStale |= !_preserveRows && row.Display != shown;
        PropagateToFollowers(_tree!, table, e);
        return level;
    }

    // CSS Properties and Values API 1 §3.3 and CSS Variables 1 §3: a standard property whose value reads var(--x) follows the animated or
    // transitioning value of --x. OneHtml re-substitutes the element's declarations with the running values placed at the animation (or
    // transition) origin; every property the effects do not write themselves then takes the result. The descendants that inherit the animated
    // custom property (the element's followers, see BuildFollowers) are resolved the same way against their own declarations, so a var() read
    // far below the animated element follows (CSS Variables 1 section 3: the value substituted is the computed value the element inherits).
    // Only pages with custom motion pay for this, and they allocate (the overrides and a computed style per tick); other pages never reach it.
    // A tick whose animated values equal the last one's changes nothing and does no work.
    private MotionLevel ApplyCustomDependents(StyleTable table, ElementEffects e, ref ComputedValues row)
    {
        // CSS Values 4 section 6.1.1: em and the other font-relative units follow an animated font-size, so the declarations are computed again.
        double font = e.FontDependent && !row.FontSize.Equals(e.Base.FontSize) ? row.FontSize : 0;
        // lh follows an animated line-height the same way.
        Length line = e.FontDependent && !row.LineHeight.Equals(e.Base.LineHeight) ? row.LineHeight : default;
        bool lineAnimated = !line.Equals(default(Length));
        bool running = font > 0 || lineAnimated || (e.CustomNow is { Count: > 0 } && HasCustomName(e.CustomNow));
        if (!running && !e.CustomApplied)
        {
            return MotionLevel.None;
        }

        if (running && e.CustomApplied && font.Equals(e.FontApplied) && line.Equals(e.LineHeightApplied) && SameCustomValues(e) && (e.CustomTainted?.Count ?? 0) == e.CustomTaintedApplied)
        {
            return MotionLevel.None;
        }

        RecursiveAI.OneHtml.Css.CustomPropertyOverrides? overrides = null;
        ComputedValues source = e.Base;
        if (running)
        {
            StyledTree? tree = _tree;
            int sourceIndex = tree is null ? -1 : tree.SourceIndexOf(e.NodeIndex);
            RecursiveAI.OneHtml.Node node = sourceIndex < 0 || _styles.IsNull ? default : _styles.Document.GetNode(sourceIndex);
            if (tree is null || node.IsNull || !node.IsElement)
            {
                return MotionLevel.None;
            }

            overrides = CustomOverridesOf(e, node);

            int parent = tree.ParentOf(e.NodeIndex);
            var declarations = new OneHtmlSource();
            declarations.Reset(_styles.GetStyle(node, overrides), inheritUndeclared: true); // inherits what its parent shows
            if (font > 0)
            {
                declarations.ForceFontSize(font / e.Base.Zoom);
            }

            if (lineAnimated)
            {
                declarations.ForceLineHeight(line.Kind == LengthKind.Px ? CssText.Px(line.Value / e.Base.Zoom) : line.Kind == LengthKind.Number ? CssText.Number(line.Value) : null);
            }

            source = table.ComputeDetached(declarations, parent < 0 ? default : tree.StyleOf(parent), parent >= 0);
            table.ResolveAnimatedWidths(ref source);
        }

        e.CustomApplied = running;
        e.FontApplied = font;
        e.LineHeightApplied = line;
        RememberCustomValues(e, running);
        e.CustomTaintedApplied = e.CustomTainted?.Count ?? 0;
        MotionLevel level = MotionLevel.None;
        ComputedValues was = row;
        for (int i = 0; i < Properties.Count; i++)
        {
            var id = (PropertyId)i;
            if (Array.IndexOf(e.Touched, id) >= 0 || PropertyAnimator.ValuesEqual(table, id, in row, in source))
            {
                continue;
            }

            table.CopyProperty(id, ref row, in source);
            MotionLevel l = LevelOf(id);
            if (l > level)
            {
                level = l;
            }
        }

        NoteStructure(in was, in row);
        // rem in the descendants of an animated root element follows it too.
        bool isRoot = font > 0 && _tree!.ParentOf(e.NodeIndex) < 0;
        ComputeEnvironment rootWas = isRoot ? table.SwapRootFont(in row) : default;
        MotionLevel below = ApplyCustomFollowers(table, e, overrides, running);
        if (isRoot)
        {
            table.RestoreRootFont(in rootWas);
        }

        return below > level ? below : level;
    }

    private RecursiveAI.OneHtml.Css.CustomPropertyOverrides CustomOverridesOf(ElementEffects e, RecursiveAI.OneHtml.Node node)
    {
        var overrides = new RecursiveAI.OneHtml.Css.CustomPropertyOverrides();
        foreach (KeyValuePair<string, string> kv in e.CustomNow ?? [])
        {
            // Animated svg attributes are held beside the custom properties, and the reserved name "--" names none.
            if (!IsCustomName(kv.Key))
            {
                continue;
            }

            bool transition = false;
            for (int i = 0; i < e.Transitions.Count && !transition; i++)
            {
                transition = string.Equals(e.Transitions[i].CustomName, kv.Key, StringComparison.Ordinal);
            }

            overrides.SetCarrying(node, kv.Key, kv.Value, transition ? RecursiveAI.OneHtml.Css.CustomPropertyOverrideOrigin.Transition : RecursiveAI.OneHtml.Css.CustomPropertyOverrideOrigin.Animation,
                IsCustomTainted(e, node, kv.Key));
        }

        return overrides;
    }

    // Followers made again between two samples start from their cascaded styles, and a sample that finds the same values does nothing, so
    // they take the running values of the last sample here.
    private void ResolveCustomFollowers(StyledTree tree, ElementEffects e)
    {
        if (!e.CustomApplied || (e.FontApplied == 0 && e.LineHeightApplied.Equals(default(Length)) && e.CustomNow is not { Count: > 0 }))
        {
            return;
        }

        int sourceIndex = tree.SourceIndexOf(e.NodeIndex);
        RecursiveAI.OneHtml.Node node = sourceIndex < 0 || _styles.IsNull ? default : _styles.Document.GetNode(sourceIndex);
        if (!node.IsNull && node.IsElement)
        {
            // rem below a root with a running font size is that size, as it is at a tick (CSS Values 4 section 6.1.2).
            bool isRoot = e.FontApplied > 0 && tree.ParentOf(e.NodeIndex) < 0;
            ComputeEnvironment rootWas = isRoot ? tree.Styles.SwapRootFont(in tree.Styles[tree.StyleOf(e.NodeIndex)]) : default;
            ApplyCustomFollowers(tree.Styles, e, CustomOverridesOf(e, node), true);
            if (isRoot)
            {
                tree.Styles.RestoreRootFont(in rootWas);
            }
        }
    }

    private static bool SameCustomValues(ElementEffects e)
    {
        Dictionary<string, string>? now = e.CustomNow, last = e.CustomLast;
        if ((now?.Count ?? 0) != (last?.Count ?? 0))
        {
            return false;
        }

        foreach (KeyValuePair<string, string> kv in now ?? [])
        {
            if (!last!.TryGetValue(kv.Key, out string? v) || !string.Equals(v, kv.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static void RememberCustomValues(ElementEffects e, bool running)
    {
        if (!running)
        {
            e.CustomLast?.Clear();
            return;
        }

        Dictionary<string, string> last = e.CustomLast ??= new Dictionary<string, string>(StringComparer.Ordinal);
        last.Clear();
        foreach (KeyValuePair<string, string> kv in e.CustomNow ?? [])
        {
            last[kv.Key] = kv.Value;
        }
    }

    // The followers of an element whose custom properties are driven: elements are resolved under the same overrides as the element itself, from
    // their own declarations and the style of their (already updated) parent, and text and markers take the inherited values of their parent.
    // Without running values the followers go back to the styles they had.
    private MotionLevel ApplyCustomFollowers(StyleTable table, ElementEffects e, RecursiveAI.OneHtml.Css.CustomPropertyOverrides? overrides, bool running)
    {
        int[] nodes = e.FollowerNodes;
        StyledTree? tree = _tree;
        if (!e.CustomDriven || nodes.Length == 0 || tree is null || (running && overrides is null))
        {
            return MotionLevel.None;
        }

        MotionLevel level = MotionLevel.None;
        var declarations = new OneHtmlSource();
        for (int f = 0; f < nodes.Length; f++)
        {
            int d = nodes[f];
            // An element with effects of its own has no row here.
            if (d >= tree.Count || !e.FollowerResolved[f])
            {
                continue;
            }

            ComputedValues source;
            if (!running)
            {
                source = table[e.FollowerOriginals[f]];
            }
            else if (tree.KindOf(d) == (byte)StyledNodeKind.Element)
            {
                int sourceIndex = tree.SourceIndexOf(d);
                RecursiveAI.OneHtml.Node node = sourceIndex < 0 || _styles.IsNull ? default : _styles.Document.GetNode(sourceIndex);
                if (node.IsNull || !node.IsElement)
                {
                    continue;
                }

                declarations.Reset(_styles.GetStyle(node, overrides!), inheritUndeclared: true);
                source = table.ComputeDetached(declarations, tree.StyleOf(tree.ParentOf(d)), true);
            }
            else
            {
                source = table[e.FollowerOriginals[f]];
                ref readonly ComputedValues up = ref table[tree.StyleOf(tree.ParentOf(d))];
                for (int i = 0; i < Properties.Count; i++)
                {
                    if (Properties.IsInherited((PropertyId)i))
                    {
                        table.CopyProperty((PropertyId)i, ref source, in up);
                    }
                }
            }

            // The style just computed still holds its border and outline widths as declared: a none style makes them 0.
            table.ResolveAnimatedWidths(ref source);
            ref ComputedValues target = ref table.MutableRow(e.FollowerRows[f]);
            ComputedValues was = target;
            for (int i = 0; i < Properties.Count; i++)
            {
                var id = (PropertyId)i;
                if (PropertyAnimator.ValuesEqual(table, id, in target, in source))
                {
                    continue;
                }

                table.CopyProperty(id, ref target, in source);
                MotionLevel l = LevelOf(id);
                if (l > level)
                {
                    level = l;
                }
            }

            NoteStructure(in was, in target);
        }

        return level;
    }

    // Set when a sample wrote, into a row the boxes were generated from, a value that asks for other boxes (a custom property behind display,
    // position or float). During a recalculation rows are fresh and the tree records the change, so the boxes are compared there.
    private bool _structureStale;

    private void NoteStructure(in ComputedValues was, in ComputedValues now) => _structureStale |= !_preserveRows && !BoxTree.SameStructure(in was, in now);

    /// <summary>True, once, when samples since the last call changed which boxes the rows ask for.</summary>
    internal bool TakeStructureStale()
    {
        bool stale = _structureStale;
        _structureStale = false;
        return stale;
    }

    private MotionLevel SampleTransition(StyleTable table, ElementEffects e, TransitionInstance t, double now, ref ComputedValues row, in InterpolationContext ctx, out bool done)
    {
        done = false;
        double local = t.LocalTime(now);
        EffectSample s = EffectTiming.Sample(local, t.Delay, t.Duration, 1, AnimationDirectionKind.Normal, AnimationFillKind.Both);
        double activeMs = t.Duration;
        if (_frameSample)
        {
            EmitTransitionEvents(e, t, s.Phase);
        }

        double eased;
        if (s.Phase == EffectPhase.After)
        {
            eased = 1;
            // Until a frame has told of the end, the transition keeps its place.
            done = _frameSample && !t.FillsForwards;
        }
        else
        {
            eased = t.Easing.Evaluate(s.Phase == EffectPhase.Before ? 0 : s.Progress, s.BeforeFlag);
        }

        MotionLevel level = MotionLevel.None;
        bool progressChanged = !t.LastProgress.Equals(eased) || t.LastPhase != s.Phase;
        t.LastProgress = eased;
        t.LastPhase = s.Phase;
        if (progressChanged)
        {
            level = t.Override is { } o ? o.Level : t.CustomName is null ? LevelOf(t.Property) : MotionLevel.None;
        }

        if (t.Override is { } replaced)
        {
            if (!done)
            {
                var sample = new EffectSample(s.Phase, true, eased, 0, false);
                for (int i = 0; i < replaced.Tracks.Length; i++)
                {
                    SampleTrack(table, e, replaced, replaced.Tracks[i], in sample, ref row, in ctx);
                }

                for (int i = 0; i < replaced.CustomTracks.Length; i++)
                {
                    SampleOrDeferCustomTrack(e, replaced, replaced.CustomTracks[i], in sample, row.FontSize);
                }
            }

            return level;
        }

        if (t.CustomName is not null)
        {
            // CSS Properties and Values API 1 §5: the animated value of a custom property is text the style reads; nothing is drawn from it directly.
            if (done)
            {
                e.CustomNow?.Remove(t.CustomName);
            }
            else
            {
                (e.CustomNow ??= new Dictionary<string, string>(StringComparer.Ordinal))[t.CustomName] = CustomText(t, eased);
            }

            return level;
        }

        if (done)
        {
            // The end value is the cascaded value, which the reset already wrote; nothing to interpolate.
            return level == MotionLevel.None ? MotionLevel.None : level;
        }

        PropertyAnimator.Interpolate(table, t.Property, in t.From, in t.To, eased, ref row, in ctx, t.Scratch);
        return level;
    }

    private MotionLevel SampleAnimation(StyleTable table, ElementEffects e, AnimationInstance a, double now, ref ComputedValues row, in InterpolationContext ctx)
    {
        double local = a.CurrentTimeAt(now);
        if (a.Trigger is { } trigger && (IsHeld(a, trigger) || (trigger.Rewound && a.HoldTime == 0 && double.IsNaN(a.StartTime))))
        {
            // Not triggered yet, or reset: only a backwards fill shows, and no event is due.
            local = Math.Min(local, a.Delay) - 1;
        }

        EffectSample s = EffectTiming.Sample(local, a.Delay, a.Duration, a.Iterations, a.Direction, a.Fill, a.EndDelay, a.IterationStart, a.Rate < 0, a.AtTimelineBoundary);
        if (a.IsScript)
        {
            if (_frameSample)
            {
                a.EventPhase = s.Phase;
            }
        }
        else if (_frameSample)
        {
            // A triggered animation can be played both ways, so its events follow the phase as on a progress timeline.
            if (a.Progress is null && a.Trigger is null)
            {
                EmitCssAnimationEvents(e, a, in s);
            }
            else
            {
                EmitProgressEvents(e, a, in s);
            }
        }

        double progress = s.Progress;
        if (s.InEffect && a.EffectEasing is { } effectEasing)
        {
            // Web Animations 1 §4.10.1: the effect's timing function turns the directed progress into the transformed progress.
            progress = effectEasing.Evaluate(progress, s.BeforeFlag);
        }

        MotionLevel level = MotionLevel.None;
        bool inEffect = s.InEffect;
        bool changed = !a.LastProgress.Equals(inEffect ? progress : double.NaN) || a.LastPhase != s.Phase;
        // CSS Transforms 1: a transformed box extends the scrollable overflow of its containers, which layout records. The frames
        // of a running effect only move what is painted, so the one that ends it lays the element out again.
        bool ends = !e.Svg && (inEffect ? s.Phase == EffectPhase.After && a.LastPhase != EffectPhase.After : a.WasInEffect) && MovesOverflow(a);
        a.LastProgress = inEffect ? progress : double.NaN;
        a.LastPhase = s.Phase;
        if (!inEffect)
        {
            // Leaving the effect (an animation without fill that ended or was cancelled) takes its values off the element.
            bool was = a.WasInEffect;
            a.WasInEffect = false;
            return Retracked(a, ends ? MotionLevel.Layout : was ? a.Level : MotionLevel.None);
        }

        if (changed || !a.WasInEffect)
        {
            level = a.Level;
        }

        level = Retracked(a, ends ? MotionLevel.Layout : level);

        a.WasInEffect = true;
        var sample = new EffectSample(s.Phase, true, progress, s.Iteration, s.Reversed);
        for (int i = 0; i < a.Tracks.Length; i++)
        {
            SampleTrack(table, e, a, a.Tracks[i], in sample, ref row, in ctx);
        }

        for (int i = 0; i < a.CustomTracks.Length; i++)
        {
            SampleOrDeferCustomTrack(e, a, a.CustomTracks[i], in sample, row.FontSize);
        }

        return level;
    }

    private static bool DrivesFrame(PropertyId[] touched)
    {
        foreach (PropertyId id in touched)
        {
            if (id is PropertyId.BackgroundColor or PropertyId.BackgroundImage or PropertyId.BorderTopColor or PropertyId.BorderRightColor
                or PropertyId.BorderBottomColor or PropertyId.BorderLeftColor or PropertyId.BorderTopWidth or PropertyId.BorderRightWidth
                or PropertyId.BorderBottomWidth or PropertyId.BorderLeftWidth or PropertyId.BorderTopStyle or PropertyId.BorderRightStyle
                or PropertyId.BorderBottomStyle or PropertyId.BorderLeftStyle)
            {
                return true;
            }
        }

        return false;
    }

    private static bool MovesOverflow(AnimationInstance a)
    {
        for (int i = 0; i < a.Tracks.Length; i++)
        {
            if (IsTransformProperty(a.Tracks[i].Property))
            {
                return true;
            }
        }

        return false;
    }

    // A property whose track went away is back at the element's own value, which the level of the remaining tracks would not say.
    private static MotionLevel Retracked(AnimationInstance a, MotionLevel level)
    {
        if (!a.Retracked)
        {
            return level;
        }

        a.Retracked = false;
        return MotionLevel.Layout;
    }

    // CSS Transitions 2 section 5: the events follow from the phase at this frame and the phase at the last one.
    private void EmitTransitionEvents(ElementEffects e, TransitionInstance t, EffectPhase phase)
    {
        double first = Math.Max(Math.Min(-t.Delay, t.Duration), 0);
        if (!t.RunSent)
        {
            t.RunSent = true;
            Emit(MotionEventKind.TransitionRun, e.Key, t.Name, first, t.StartTime, t.Order, t);
        }

        // No time at all is a cancel, never an end (the table of CSS Transitions 2 section 5).
        if (phase == EffectPhase.Idle)
        {
            if (t.EventPhase is EffectPhase.Before or EffectPhase.Active)
            {
                Emit(MotionEventKind.TransitionCancel, e.Key, t.Name, first, Clock, t.Order, t);
            }

            t.EventPhase = phase;
            return;
        }

        EffectPhase was = t.EventPhase == EffectPhase.Idle ? EffectPhase.Before : t.EventPhase;
        EffectPhase now = phase;
        t.EventPhase = phase;
        if (was == now)
        {
            return;
        }

        double startAt = t.StartTime + Math.Max(t.Delay, 0), endAt = t.StartTime + t.Delay + t.Duration;
        if (was == EffectPhase.Before)
        {
            Emit(MotionEventKind.TransitionStart, e.Key, t.Name, first, startAt, t.Order, t);
            if (now == EffectPhase.After)
            {
                Emit(MotionEventKind.TransitionEnd, e.Key, t.Name, t.Duration, endAt, t.Order, t);
            }
        }
        else if (was == EffectPhase.After)
        {
            Emit(MotionEventKind.TransitionStart, e.Key, t.Name, t.Duration, endAt, t.Order, t);
            if (now == EffectPhase.Before)
            {
                // CSS Transitions 2 section 5 lists the start first, so both are scheduled for the one moment.
                Emit(MotionEventKind.TransitionEnd, e.Key, t.Name, first, endAt, t.Order, t);
            }
        }
        else
        {
            bool back = now == EffectPhase.Before;
            Emit(MotionEventKind.TransitionEnd, e.Key, t.Name, back ? first : t.Duration, back ? startAt : endAt, t.Order, t);
        }
    }

    // Losing its time is no end for an animation: what was waiting or running is cancelled (CSS Animations 2 section 4.2).
    private void EmitIdle(ElementEffects e, AnimationInstance a, double elapsed)
    {
        bool cancelled = a.EventPhase is EffectPhase.Before or EffectPhase.Active;
        if (cancelled && InSkippedContents(e.Key))
        {
            // CSS Containment 2 section 4: held like any other event until the subtree shows again.
            a.Finished = a.Progress is null;
            return;
        }

        if (cancelled)
        {
            Emit(MotionEventKind.AnimationCancel, e.Key, a.Name, elapsed, Clock, a.Order, a);
        }

        a.EventPhase = EffectPhase.Idle;
        a.LastIteration = double.NaN;
        a.Finished = a.Progress is null;
    }

    // CSS Animations 1 section 4.2: the same, with an event at each new iteration.
    private void EmitCssAnimationEvents(ElementEffects e, AnimationInstance a, in EffectSample s)
    {
        double active = EffectTiming.ActiveDuration(a.Duration, a.Iterations);
        double first = Math.Max(Math.Min(-a.Delay, active), 0);
        if (!double.IsNaN(a.StartTime))
        {
            a.LastStart = a.StartTime;
        }
        else if (double.IsNaN(a.LastStart))
        {
            // Paused from the start: its events are due now, after whatever ended at an earlier time, not at the timeline's zero.
            a.LastStart = Clock;
        }

        double startAt = a.LastStart + a.Delay;
        if (s.Phase == EffectPhase.Idle)
        {
            EmitIdle(e, a, first);
            return;
        }

        EffectPhase was = a.EventPhase == EffectPhase.Idle ? EffectPhase.Before : a.EventPhase;
        EffectPhase now = s.Phase;
        bool due = was != now || (now == EffectPhase.Active && !double.IsNaN(a.LastIteration) && s.Iteration != a.LastIteration);
        if (due && InSkippedContents(e.Key))
        {
            // CSS Containment 2 section 4: a skipped subtree hears nothing; what is due is sent once it shows again.
            a.Finished = a.Progress is null && s.Phase is EffectPhase.After or EffectPhase.Idle;
            return;
        }

        a.EventPhase = s.Phase;
        if (was != now)
        {
            if (was == EffectPhase.Before)
            {
                Emit(MotionEventKind.AnimationStart, e.Key, a.Name, first, startAt, a.Order, a);
                if (now == EffectPhase.After)
                {
                    Emit(MotionEventKind.AnimationEnd, e.Key, a.Name, active, startAt + active, a.Order, a);
                }
            }
            else if (was == EffectPhase.After)
            {
                Emit(MotionEventKind.AnimationStart, e.Key, a.Name, active, startAt + active, a.Order, a);
                if (now == EffectPhase.Before)
                {
                    // CSS Animations 2 section 4.2 lists the start first, so both are scheduled for the one moment.
                    Emit(MotionEventKind.AnimationEnd, e.Key, a.Name, first, startAt + active, a.Order, a);
                }
            }
            else
            {
                bool back = now == EffectPhase.Before;
                Emit(MotionEventKind.AnimationEnd, e.Key, a.Name, back ? first : active, back ? startAt : startAt + active, a.Order, a);
            }
        }
        else if (now == EffectPhase.Active && !double.IsNaN(a.LastIteration) && s.Iteration != a.LastIteration)
        {
            // The elapsed time is the iteration boundary that was crossed: going back, the start of the iteration left.
            double boundary = Math.Max(s.Iteration, a.LastIteration) * a.Duration;
            Emit(MotionEventKind.AnimationIteration, e.Key, a.Name, boundary, startAt + boundary, a.Order, a);
        }

        a.LastIteration = now == EffectPhase.Active ? s.Iteration : double.NaN;

        a.Finished = a.Progress is null && s.Phase is EffectPhase.After or EffectPhase.Idle;
    }

    private static void SampleTrack(StyleTable table, ElementEffects e, AnimationInstance a, PropertyTrack track, in EffectSample s, ref ComputedValues row, in InterpolationContext ctx)
    {
        double[] offsets = track.Offsets;
        int last = offsets.Length - 1;
        double p = s.Progress;
        int i = 0;
        while (i < last - 1 && offsets[i + 1] <= p)
        {
            i++;
        }

        double o0 = offsets[i], o1 = offsets[i + 1];
        // Web Animations 1 section 5.3.4: before the start, the first of several keyframes at offset 0 applies.
        double local = o1 > o0 ? (p - o0) / (o1 - o0) : p < o0 ? 0 : 1;
        EasingFunction easing = track.Easings[i] ?? a.Easing;
        double eased = easing.Evaluate(local, s.BeforeFlag);
        int fi = track.Values[i], ti = track.Values[i + 1];
        // Web Animations 1 section 5.3.3: a missing keyframe value is the neutral value, so that end is whatever the effects below this one left.
        ComputedValues under = default;
        if (fi < 0 || ti < 0)
        {
            under = row;
        }

        ref readonly ComputedValues from = ref (fi < 0 ? ref under : ref a.KeyframeValues[fi]);
        ref readonly ComputedValues to = ref (ti < 0 ? ref under : ref a.KeyframeValues[ti]);
        if (track.Composites is { } composites && (composites[i] != Interaction.AnimationComposite.Replace || composites[i + 1] != Interaction.AnimationComposite.Replace))
        {
            // Web Animations 1 §5.4.4: each keyframe value is combined with the value underneath (the row as the earlier effects left it)
            // before the two are interpolated; the replace operation leaves the keyframe's own value.
            ComputedValues f = row, t = row;
            if (fi >= 0)
            {
                PropertyAnimator.Combine(table, track.Property, in row, in from, composites[i], ref f);
            }

            if (ti >= 0)
            {
                PropertyAnimator.Combine(table, track.Property, in row, in to, composites[i + 1], ref t);
            }

            PropertyAnimator.Interpolate(table, track.Property, in f, in t, eased, ref row, in ctx, a.Scratch);
            return;
        }

        PropertyAnimator.Interpolate(table, track.Property, in from, in to, eased, ref row, in ctx, a.Scratch);
    }

    private static string PropertyIdName(PropertyId id) => Properties.NameOf(id);

    // ------------------------------------------------------------------------------------------------------------ cancel

    // Script animations are not the style sheet's to cancel: when the element is gone they only lose their place in its effect list and
    // attach again if the element comes back (Web Animations 1 §5.5: an animation lives as long as script holds it or it is relevant).
    private void CancelAll(ElementEffects e, double now)
    {
        foreach (TransitionInstance t in e.Transitions)
        {
            CancelTransition(e, t, now);
        }

        e.Transitions.Clear();
        foreach (AnimationInstance a in e.Animations)
        {
            if (a.IsScript)
            {
                a.Attached = false;
            }
            else
            {
                CancelAnimation(e, a, now);
            }
        }

        e.Animations.Clear();
        e.Touched = [];
    }

    private bool _onlyDisplay;

    private void CancelAllExceptDisplayTransition(ElementEffects e, double now)
    {
        for (int i = e.Transitions.Count - 1; i >= 0; i--)
        {
            TransitionInstance t = e.Transitions[i];
            if (t.CustomName is not null || t.Property != PropertyId.Display)
            {
                CancelTransition(e, t, now);
                e.Transitions.RemoveAt(i);
            }
        }

        for (int i = e.Animations.Count - 1; i >= 0; i--)
        {
            if (!e.Animations[i].IsScript)
            {
                CancelAnimation(e, e.Animations[i], now);
                e.Animations.RemoveAt(i);
            }
        }

        e.Touched = [];
    }

    private void CancelTransition(ElementEffects e, TransitionInstance t, double now)
    {
        if (t.RunSent && t.EventPhase != EffectPhase.After)
        {
            double local = t.LocalTime(now);
            Emit(MotionEventKind.TransitionCancel, e.Key, t.Name, Math.Max(Math.Min(local - t.Delay, t.Duration), 0), now, t.Order, t);
            t.EventPhase = EffectPhase.Idle;
        }

        if (t.Handle is not null && t.PlayState != PlayStateKind.Idle)
        {
            t.Cancel();
        }

        Unregister(t);
    }

    private void CancelAnimation(ElementEffects e, AnimationInstance a, double now)
    {
        _keyframeBlocks -= a.KeyframeBlocks;
        a.KeyframeBlocks = 0;
        if (a.EventPhase is EffectPhase.Before or EffectPhase.Active)
        {
            double local = a.CurrentTimeAt(now);
            double active = EffectTiming.ActiveDuration(a.Duration, a.Iterations);
            Emit(MotionEventKind.AnimationCancel, e.Key, a.Name, Math.Max(Math.Min((double.IsNaN(local) ? 0 : local) - a.Delay, active), 0), now, a.Order, a);
            a.EventPhase = EffectPhase.Idle;
        }

        if (a.Handle is not null && !a.IsScript)
        {
            if (a.PlayState != PlayStateKind.Idle)
            {
                a.Cancel();
            }

            Unregister(a);
        }
    }
}
