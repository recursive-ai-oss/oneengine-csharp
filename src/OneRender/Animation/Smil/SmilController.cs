using RecursiveAI.OneHtml;

namespace OneRender.Animation.Smil;

/// <summary>What the animations of one element show: attribute texts, SVG properties and the supplemental transform of motion.</summary>
internal sealed class SmilOverride
{
    public Dictionary<string, string>? Attributes;
    public Dictionary<string, string>? Properties;
    public string? Motion;

    public bool SameAs(SmilOverride other) =>
        string.Equals(Motion, other.Motion, StringComparison.Ordinal) && Same(Attributes, other.Attributes) && Same(Properties, other.Properties);

    private static bool Same(Dictionary<string, string>? a, Dictionary<string, string>? b)
    {
        if (a is null || b is null)
        {
            return ReferenceEquals(a, b);
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, string> pair in a)
        {
            if (!b.TryGetValue(pair.Key, out string? other) || !string.Equals(other, pair.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// The SVG animations of one page: the animation elements of its document, a time container for each outermost <c>svg</c>, and what
/// each animated element shows at the host's time. It has no clock: every time is given to it.
/// </summary>
internal sealed partial class SmilController
{
    // Most animation elements one document runs; further ones are left alone.
    private const int MaxAnimations = 4096;

    private Document? _document;
    private Dictionary<ulong, SmilElement> _elements = [];
    private readonly Dictionary<ulong, SmilTimeline> _timelines = [];
    private readonly Dictionary<SmilElement, SmilTimeline> _timelineOf = [];
    private Dictionary<int, SmilOverride> _overrides = [];
    private Func<Node, ulong> _keyOf = static n => (ulong)n.Index;

    /// <summary>The host time, in seconds, at which the document began; new time containers start there.</summary>
    public double Start { get; private set; }

    /// <summary>The host time of the last sample, in seconds.</summary>
    public double Host { get; private set; }

    /// <summary>
    /// What animations of <c>class</c> show at the last sample, by node index; null when there are none. The same instance for as long
    /// as the values are the same.
    /// </summary>
    public IReadOnlyDictionary<int, string>? Classes { get; private set; }

    public bool HasAnimations => _elements.Count > 0;

    public bool HasTimelines => _timelines.Count > 0;

    /// <summary>Drops what was read from the document and all state, for a change of how its nodes are identified.</summary>
    public void Forget()
    {
        _document = null;
        _elements.Clear();
        _timelines.Clear();
        _timelineOf.Clear();
        _overrides.Clear();
        Classes = null;
    }

    public void Restart(double host)
    {
        Start = host;
        foreach (SmilTimeline t in _timelines.Values)
        {
            t.Origin = host;
            t.Restart();
        }
    }

    /// <summary>True when there are SVG animations to read from a document not yet looked at.</summary>
    public bool IsStale(Document document) => !ReferenceEquals(document, _document);

    /// <summary>
    /// Takes in a document that differs from the one looked at (<paramref name="from"/>) in text nodes alone, without walking it: where that
    /// document had no animation and no timeline, this one has none. False when it has to be read with <see cref="Sync"/>.
    /// </summary>
    public bool TryCarry(Document from, Document to)
    {
        if (!ReferenceEquals(_document, from) || _timelines.Count != 0 || _elements.Count != 0 || _timelineOf.Count != 0)
        {
            return false;
        }

        _document = to;
        _overrides.Clear();
        return true;
    }

    public bool IsRunning()
    {
        foreach (SmilTimeline t in _timelines.Values)
        {
            if (t.Events.Count > 0 || t.Sought || t.IsRunning())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The override of an element of the document last looked at, or null.</summary>
    public SmilOverride? Of(Node element) =>
        _overrides.Count > 0 && ReferenceEquals(element.Document, _document) && _overrides.TryGetValue(element.Index, out SmilOverride? o) ? o : null;

    public static bool IsSvg(Node n) => n.Kind == NodeKind.Element && n.Namespace == ElementNamespace.Svg;

    private static SmilKind KindOf(Node n) => n.LocalName switch
    {
        "animate" or "animateColor" => SmilKind.Animate,
        "set" => SmilKind.Set,
        "animateTransform" => SmilKind.Transform,
        "animateMotion" => SmilKind.Motion,
        _ => SmilKind.None,
    };

    /// <summary>The outermost <c>svg</c> element at or above an SVG element; the null node outside any.</summary>
    public static Node Container(Node n)
    {
        Node found = default;
        for (; !n.IsNull && IsSvg(n); n = n.Parent)
        {
            if (n.LocalName == "svg")
            {
                found = n;
            }
        }

        return found;
    }

    /// <summary>
    /// Takes in a document when it is not the one already looked at: finds the animation elements, keeps the state of those it knew
    /// (by <paramref name="keyOf"/>) and reads the timing of new or changed ones. True when the document was another one.
    /// </summary>
    public bool Sync(Document document, Func<Node, ulong>? keyOf = null)
    {
        if (ReferenceEquals(document, _document))
        {
            return false;
        }

        _keyOf = keyOf ?? (static n => (ulong)n.Index);
        _document = document;
        _overrides.Clear(); // by node index, which another document numbers anew
        Classes = null;

        // With nothing known from before and no animation element anywhere, there is nothing to take in: seen without a walk.
        if (_timelines.Count == 0 && _elements.Count == 0 && !HoldsAnimationElement(document))
        {
            _timelineOf.Clear();
            return true;
        }

        // A document without animation elements, the common one, is only walked, after every edit: a page of svg icons must not pay for
        // their timelines. A drawing's timeline is then made when it is asked for.
        int first = -1;
        bool animates = false;
        var all = document.InTreeOrder;
        for (int i = 0; i < all.Count; i++)
        {
            Node n = all[i];
            if (IsSvg(n))
            {
                first = first < 0 ? i : first;
                if (KindOf(n) != SmilKind.None)
                {
                    animates = true;
                    break;
                }
            }
        }

        if (!animates)
        {
            if (first < 0)
            {
                _timelines.Clear();
            }

            // Timelines already asked for stay, with their clocks.
            foreach (SmilTimeline timeline in _timelines.Values)
            {
                timeline.Elements.Clear();
                timeline.Link(new Dictionary<string, SmilElement>(), []);
            }

            _elements.Clear();
            _timelineOf.Clear();
            return true;
        }

        var found = new Dictionary<ulong, SmilElement>();
        var fresh = new List<SmilElement>();
        var order = new Dictionary<SmilTimeline, List<SmilElement>>();
        var containers = new Dictionary<ulong, SmilTimeline>();
        var chosen = new Dictionary<int, int>();
        for (int i = first; i < all.Count && found.Count < MaxAnimations; i++)
        {
            Node n = all[i];
            if (!IsSvg(n))
            {
                continue;
            }

            SmilKind kind = KindOf(n);
            bool svg = kind == SmilKind.None && n.LocalName == "svg" && !IsSvg(n.Parent);
            if (kind == SmilKind.None && !svg)
            {
                continue;
            }

            Node container = svg ? n : Container(n);
            if (container.IsNull || !IsAttached(container))
            {
                continue;
            }

            ulong containerKey = _keyOf(container);
            if (!containers.TryGetValue(containerKey, out SmilTimeline? timeline))
            {
                if (!_timelines.TryGetValue(containerKey, out timeline))
                {
                    timeline = new SmilTimeline { Origin = Start };
                }

                containers[containerKey] = timeline;
                order[timeline] = [];
            }

            // SVG 2 section 5.7: an animation element that conditional processing leaves out does not run. Its drawing still has a timeline.
            if (svg || !PassesConditions(n, chosen))
            {
                continue;
            }

            ulong key = _keyOf(n);
            if (!_elements.TryGetValue(key, out SmilElement? e) || e.Kind != kind || !_timelineOf.TryGetValue(e, out SmilTimeline? old) || old != timeline)
            {
                e = new SmilElement { Key = key, Kind = kind };
            }

            e.Node = n;
            e.Order = found.Count;
            e.Target = TargetOf(document, n);
            found[key] = e;
            order[timeline].Add(e);
            if (ReadTiming(e))
            {
                fresh.Add(e);
            }
        }

        _elements = found;
        _timelines.Clear();
        _timelineOf.Clear();
        foreach (KeyValuePair<ulong, SmilTimeline> pair in containers)
        {
            SmilTimeline timeline = pair.Value;
            _timelines[pair.Key] = timeline;
            List<SmilElement> members = order[timeline];
            timeline.Elements.Clear();
            timeline.Elements.AddRange(members);
            var byId = new Dictionary<string, SmilElement>(StringComparer.Ordinal);
            var begun = new List<SmilElement>();
            foreach (SmilElement e in members)
            {
                _timelineOf[e] = timeline;
                if (e.Node.GetAttribute("id") is { Length: > 0 } id)
                {
                    byId.TryAdd(id, e);
                }
            }

            foreach (SmilElement e in fresh)
            {
                if (_timelineOf.TryGetValue(e, out SmilTimeline? t) && t == timeline)
                {
                    begun.Add(e);
                }
            }

            timeline.Link(byId, begun);
        }

        return true;
    }

    // Whether any node the document holds, attached or not, is an SVG animation element. Only the SVG elements are looked at: the
    // namespaces are searched several at a time, and this is asked after every edit.
    private static bool HoldsAnimationElement(Document document)
    {
        ReadOnlySpan<byte> namespaces = document.Arena.Ns.AsSpan(0, document.NodeCount);
        for (int i = 0, at; (at = namespaces[i..].IndexOf((byte)ElementNamespace.Svg)) >= 0; i++)
        {
            i += at;
            Node n = document.GetNode(i);
            if (IsSvg(n) && KindOf(n) != SmilKind.None)
            {
                return true;
            }
        }

        return false;
    }

    // An element is left out when it or an element around it fails a test attribute, or is a child of a switch that chose another.
    private static bool PassesConditions(Node n, Dictionary<int, int> chosen)
    {
        for (; !n.IsNull && IsSvg(n); n = n.Parent)
        {
            if (!TestsHold(n))
            {
                return false;
            }

            Node parent = n.Parent;
            if (parent.IsNull || !IsSvg(parent) || parent.LocalName != "switch")
            {
                continue;
            }

            // Remembered for each switch: its animated children are as many as the document likes.
            if (!chosen.TryGetValue(parent.Index, out int first))
            {
                first = -1;
                for (Node child = parent.FirstChild; !child.IsNull; child = child.NextSibling)
                {
                    if (IsSvg(child) && child.LocalName is not ("title" or "desc" or "metadata" or "script" or "style") && TestsHold(child))
                    {
                        first = child.Index;
                        break;
                    }
                }

                chosen[parent.Index] = first;
            }

            if (first != n.Index)
            {
                return false;
            }
        }

        return true;
    }

    // The same answers as the renderer of the drawing gives: no extensions are supported and the language is English.
    private static bool TestsHold(Node n)
    {
        if (n.HasAttribute("requiredExtensions") || n.GetAttribute("requiredFeatures") is { } features && features.AsSpan().Trim().IsEmpty)
        {
            return false;
        }

        if (n.GetAttribute("systemLanguage") is not { } languages)
        {
            return true;
        }

        foreach (Range range in languages.AsSpan().Split(','))
        {
            ReadOnlySpan<char> tag = languages.AsSpan(range).Trim();
            if (tag.Equals("en", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAttached(Node n)
    {
        while (!n.IsNull && n.Kind == NodeKind.Element)
        {
            n = n.Parent;
        }

        return !n.IsNull && n.Kind == NodeKind.Document;
    }

    private static string? Href(Node n)
    {
        string? plain = n.GetAttribute("href");
        if (plain is not null)
        {
            return plain;
        }

        foreach (Attr a in n.Attributes)
        {
            if (a.QualifiedName == "xlink:href")
            {
                return a.Value.ToString();
            }
        }

        return null;
    }

    private static Node Referenced(Document document, string? href) =>
        href is { Length: > 1 and < 4096 } && href.Trim() is ['#', ..] fragment ? document.GetElementById(Uri.UnescapeDataString(fragment[1..])) : default;

    // SVG Animations 2 "the href attribute": the referenced element, else the parent.
    private static Node TargetOf(Document document, Node animation)
    {
        Node target = Href(animation) is { } href ? Referenced(document, href) : animation.Parent;
        return !target.IsNull && IsSvg(target) ? target : default;
    }

    // Reads the timing attributes; true when the element is new or they differ from what it ran with.
    private static bool ReadTiming(SmilElement e)
    {
        Node n = e.Node;
        string? begin = n.GetAttribute("begin"), end = n.GetAttribute("end"), dur = n.GetAttribute("dur"), count = n.GetAttribute("repeatCount"),
            span = n.GetAttribute("repeatDur"), min = n.GetAttribute("min"), max = n.GetAttribute("max"), restart = n.GetAttribute("restart"), fill = n.GetAttribute("fill");
        string signature = string.Join('\u0001', "s", begin, end, dur, count, span, min, max, restart, e.Target.IsNull ? "none" : "target");
        e.Freeze = fill == "freeze";
        if (signature == e.Signature)
        {
            return false;
        }

        e.Signature = signature;
        e.Begins = begin is null ? [new SmilSyntax.Condition(SmilSyntax.ConditionKind.Offset, 0, null, null, 0)] : SmilSyntax.Conditions(begin) ?? [];
        e.Ends = end is null ? null : SmilSyntax.Conditions(end);
        if (e.Target.IsNull)
        {
            e.Begins = []; // nothing to animate: it never starts
        }

        e.Simple = dur is not null && SmilSyntax.TryClock(dur, out double d) && d > 0 ? d : double.PositiveInfinity;
        e.RepeatCount = count?.Trim() == "indefinite" ? double.PositiveInfinity : count is not null && SmilSyntax.TryNumber(count, out double c) && c > 0 ? c : double.NaN;
        e.RepeatDur = span?.Trim() == "indefinite" ? double.PositiveInfinity : span is not null && SmilSyntax.TryClock(span, out double r) && r > 0 ? r : double.NaN;
        e.Min = min is not null && SmilSyntax.TryClock(min, out double lo) ? lo : 0;
        e.Max = max is not null && SmilSyntax.TryClock(max, out double hi) && hi > 0 ? hi : double.PositiveInfinity;
        e.Restart = restart?.Trim() switch
        {
            "never" => SmilRestart.Never,
            "whenNotActive" => SmilRestart.WhenNotActive,
            _ => SmilRestart.Always,
        };
        return true;
    }

    public SmilTimeline? TimelineOf(Node svgElement)
    {
        Node container = Container(svgElement);
        if (container.IsNull)
        {
            return null;
        }

        ulong key = _keyOf(container);
        if (!_timelines.TryGetValue(key, out SmilTimeline? timeline) && ReferenceEquals(container.Document, _document))
        {
            _timelines[key] = timeline = new SmilTimeline { Origin = Start };
            timeline.AdvanceTo(timeline.DocumentTime(Host));
        }

        return timeline;
    }

    public SmilElement? ElementOf(Node animation, out SmilTimeline? timeline)
    {
        timeline = null;
        if (animation.IsNull || !ReferenceEquals(animation.Document, _document) || !_elements.TryGetValue(_keyOf(animation), out SmilElement? e))
        {
            return null;
        }

        timeline = _timelineOf[e];
        return e;
    }

    /// <summary>Brings every time container to the host time.</summary>
    public void Advance(double host)
    {
        Host = host;
        foreach (SmilTimeline t in _timelines.Values)
        {
            t.AdvanceTo(t.DocumentTime(host));
        }
    }

    /// <summary>The events since the last call, in the order they happened in each container.</summary>
    public void TakeEvents(List<SmilEvent> into)
    {
        foreach (SmilTimeline t in _timelines.Values)
        {
            into.AddRange(t.Events);
            t.Events.Clear();
        }
    }

    /// <summary>The event names begin and end lists wait for.</summary>
    public void EventNames(HashSet<string> into)
    {
        foreach (SmilElement e in _elements.Values)
        {
            Add(e.Begins);
            Add(e.Ends);
        }

        void Add(List<SmilSyntax.Condition>? list)
        {
            for (int i = 0; list is not null && i < list.Count; i++)
            {
                if (list[i].Kind == SmilSyntax.ConditionKind.Event)
                {
                    into.Add(list[i].Name!);
                }
                else if (list[i].Kind == SmilSyntax.ConditionKind.AccessKey)
                {
                    into.Add("keydown");
                }
            }
        }
    }

    /// <summary>An event reached <paramref name="target"/>: the conditions that wait for it get an instance time.</summary>
    /// <returns>True when an element was waiting for it.</returns>
    public bool OnEvent(string type, Node target, bool bubbles, string? key, double host)
    {
        if (_document is null || target.IsNull || !ReferenceEquals(target.Document, _document))
        {
            return false;
        }

        bool heard = false;

        foreach (SmilElement e in _elements.Values)
        {
            SmilTimeline timeline = _timelineOf[e];
            for (int list = 0; list < 2; list++)
            {
                List<SmilSyntax.Condition>? conditions = list == 0 ? e.Begins : e.Ends;
                for (int i = 0; conditions is not null && i < conditions.Count; i++)
                {
                    SmilSyntax.Condition c = conditions[i];
                    bool met = c.Kind == SmilSyntax.ConditionKind.Event && c.Name == type && Reaches(target, c.Id is null ? e.Target : _document.GetElementById(c.Id), bubbles)
                        || c.Kind == SmilSyntax.ConditionKind.AccessKey && type == "keydown" && c.Name == key;
                    if (met)
                    {
                        double now = timeline.DocumentTime(host);
                        timeline.AdvanceTo(now);
                        timeline.AddInstance(e, list == 0, now + c.Offset);
                        heard = true;
                    }
                }
            }
        }

        return heard;
    }

    // True when a listener on `at` hears an event aimed at `target`.
    private static bool Reaches(Node target, Node at, bool bubbles)
    {
        if (at.IsNull)
        {
            return false;
        }

        for (Node n = target; !n.IsNull; n = n.Parent)
        {
            if (n.Index == at.Index)
            {
                return true;
            }

            if (!bubbles)
            {
                break;
            }
        }

        return false;
    }
}
