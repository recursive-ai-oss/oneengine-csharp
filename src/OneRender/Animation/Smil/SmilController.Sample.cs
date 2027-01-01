using System.Globalization;
using System.Linq;
using OneRender.Painting;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation.Smil;

// The sandwich of SVG Animations 2: the animations of one attribute of one element applied in priority order to its underlying value.
internal sealed partial class SmilController
{
    private const string MotionName = "\u0001motion";

    private readonly record struct Layer(SmilElement Element, double Progress, int Iteration, double Begin);

    private readonly Dictionary<(int Target, string Name, bool Css), List<Layer>> _layers = [];
    private readonly List<(int Target, string Name, bool Css)> _order = [];
    private StyleSource _styles;
    private Dictionary<int, SmilOverride> _next = [];

    /// <summary>
    /// Works out what every animated element shows at the last <see cref="Advance"/>; <paramref name="changed"/> receives the node
    /// indices of those that show something else than after the previous sample.
    /// </summary>
    public void Sample(StyleSource styles, List<Node> changed)
    {
        if (_document is null)
        {
            return;
        }

        _styles = styles;
        _layers.Clear();
        _order.Clear();
        foreach (SmilElement e in _elements.Values)
        {
            if (e.Kind == SmilKind.None || e.Target.IsNull || !_timelineOf[e].TrySample(e, out double progress, out int iteration, out double begin))
            {
                continue;
            }

            string? name = e.Kind == SmilKind.Motion ? MotionName : e.Node.GetAttribute("attributeName")?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 64)
            {
                continue;
            }

            if (name == "xlink:href")
            {
                name = "href";
            }

            // SVG Animations 2 "the attributeType attribute": `CSS` names a property, the geometry ones of SVG 2 among them, so it
            // does nothing to another attribute. A
            // presentation attribute animated as `XML` shows in its property too.
            bool css = e.Kind is SmilKind.Animate or SmilKind.Set && IsProperty(name);
            if (!css && name is not ("d" or "x" or "y" or "width" or "height" or "rx" or "ry" or "cx" or "cy" or "r") && e.Kind is SmilKind.Animate or SmilKind.Set && e.Node.GetAttribute("attributeType")?.Trim() == "CSS")
            {
                continue;
            }
            var key = (e.Target.Index, name, css);
            if (!_layers.TryGetValue(key, out List<Layer>? layers))
            {
                _layers[key] = layers = [];
                _order.Add(key);
            }

            layers.Add(new Layer(e, progress, iteration, begin));
        }

        // A page whose drawings show nothing of an animation costs a frame nothing.
        if (_order.Count == 0 && _overrides.Count == 0)
        {
            _styles = default;
            return;
        }

        // Parents first, so that what inherits sees what they show; `color` before what says currentColor.
        _order.Sort((a, b) => a.Target != b.Target ? _document.PlaceOf(a.Target).CompareTo(_document.PlaceOf(b.Target))
            : (a.Name == "color") != (b.Name == "color") ? (a.Name == "color" ? -1 : 1) : string.CompareOrdinal(a.Name, b.Name));
        _next = [];
        foreach ((int Target, string Name, bool Css) key in _order)
        {
            List<Layer> layers = _layers[key];
            layers.Sort(static (a, b) => a.Begin != b.Begin ? a.Begin.CompareTo(b.Begin) : a.Element.Order.CompareTo(b.Element.Order));
            Node target = _document.GetNode(key.Target);
            if (key.Name == MotionName)
            {
                if (Motion(target, layers) is { } motion)
                {
                    Entry(key.Target).Motion = motion;
                }

                continue;
            }

            if (Compose(target, key.Name, key.Css, layers) is { } value)
            {
                SmilOverride o = Entry(key.Target);
                if (key.Css)
                {
                    (o.Properties ??= new Dictionary<string, string>(StringComparer.Ordinal))[key.Name] = value;
                }
                else
                {
                    (o.Attributes ??= new Dictionary<string, string>(StringComparer.Ordinal))[key.Name] = value;
                }
            }
        }

        foreach (KeyValuePair<int, SmilOverride> pair in _next)
        {
            if (!_overrides.TryGetValue(pair.Key, out SmilOverride? old) || !old.SameAs(pair.Value))
            {
                changed.Add(_document.GetNode(pair.Key));
            }
        }

        foreach (int gone in _overrides.Keys)
        {
            if (!_next.ContainsKey(gone))
            {
                changed.Add(_document.GetNode(gone));
            }
        }

        _overrides = _next;
        _styles = default;
        TakeClasses();

        SmilOverride Entry(int target)
        {
            if (!_next.TryGetValue(target, out SmilOverride? o))
            {
                _next[target] = o = new SmilOverride();
            }

            return o;
        }
    }

    private void TakeClasses()
    {
        Dictionary<int, string>? classes = null;
        foreach (KeyValuePair<int, SmilOverride> pair in _overrides)
        {
            if (pair.Value.Attributes?.GetValueOrDefault("class") is { } value)
            {
                (classes ??= [])[pair.Key] = value;
            }
        }

        if (classes is null || Classes is not { } old || old.Count != classes.Count
            || !classes.All(c => old.TryGetValue(c.Key, out string? same) && same == c.Value))
        {
            Classes = classes;
        }
    }

    public static bool IsProperty(string name) => Array.IndexOf(SvgSerializer.CascadedProperties, name) >= 0;

    private static bool IsColor(string name) => name is "fill" or "stroke" or "stop-color" or "flood-color" or "lighting-color" or "color";

    private static bool IsNumeric(string name) => name is "x" or "y" or "width" or "height" or "cx" or "cy" or "r" or "rx" or "ry"
        or "x1" or "y1" or "x2" or "y2" or "fx" or "fy" or "fr" or "offset" or "opacity" or "fill-opacity" or "stroke-opacity" or "stroke-width"
        or "stroke-dasharray" or "stroke-dashoffset" or "stroke-miterlimit" or "stop-opacity" or "flood-opacity" or "font-size" or "letter-spacing"
        or "word-spacing" or "dx" or "dy" or "rotate" or "points" or "viewBox" or "refX" or "refY" or "markerWidth" or "markerHeight" or "orient"
        or "startOffset" or "textLength" or "pathLength" or "stdDeviation" or "k1" or "k2" or "k3" or "k4" or "surfaceScale" or "specularConstant"
        or "specularExponent" or "diffuseConstant" or "kernelMatrix" or "kernelUnitLength" or "values" or "tableValues" or "slope" or "intercept"
        or "amplitude" or "exponent" or "seed" or "scale" or "azimuth" or "elevation" or "limitingConeAngle" or "pointsAtX" or "pointsAtY"
        or "pointsAtZ" or "z" or "baseFrequency" or "numOctaves" or "radius" or "order" or "targetX" or "targetY" or "divisor" or "bias";

    private static bool IsInteger(string name) => name is "order" or "targetX" or "targetY" or "numOctaves";

    internal static bool IsInherited(string name) => name is not ("clip-path" or "display" or "filter" or "flood-color" or "flood-opacity"
        or "lighting-color" or "mask" or "mask-type" or "opacity" or "stop-color" or "stop-opacity" or "text-decoration" or "vector-effect");

    private static string Initial(string name) => name switch
    {
        "fill" or "stop-color" or "flood-color" or "color" => "black",
        "lighting-color" => "white",
        "stroke" or "clip-path" or "mask" or "filter" or "stroke-dasharray" or "marker-start" or "marker-mid" or "marker-end" => "none",
        "opacity" or "fill-opacity" or "stroke-opacity" or "stop-opacity" or "flood-opacity" or "stroke-width" => "1",
        "stroke-dashoffset" => "0",
        "stroke-miterlimit" => "4",
        "font-size" => "16px",
        "visibility" => "visible",
        "display" => "inline",
        _ => string.Empty,
    };

    /// <summary>The value of a property without any SVG animation on the element itself: cascade, presentation attribute, inheritance.</summary>
    public string Underlying(Node element, string name, Func<Node, ComputedStyle?>? cascade = null)
    {
        cascade ??= n => _styles.IsNull ? null : _styles.GetStyle(n);
        for (int depth = 0; depth < 1024 && !element.IsNull && element.Kind == NodeKind.Element; depth++)
        {
            string? text = null;
            if (cascade(element) is { } style)
            {
                if (style.IsDeclared(name) && style.GetValue(name) is { IsInitial: false } declared)
                {
                    text = declared.Text;
                }
            }

            text ??= element.GetAttribute(name);
            if (text is not null && text.Trim() != "inherit")
            {
                return text.Trim();
            }

            if (text is null && !IsInherited(name))
            {
                break;
            }

            element = element.Parent;
            if (!element.IsNull && _next.TryGetValue(element.Index, out SmilOverride? above) && above.Properties?.GetValueOrDefault(name) is { } shown)
            {
                return shown;
            }
        }

        return Initial(name);
    }

    // ------------------------------------------------------------------ values

    private readonly record struct ValueContext(Node Target, string Name, bool Css);

    // The value a text stands for; null when the attribute cannot take it, which leaves the animation without effect.
    private SmilValue? Parse(string text, in ValueContext context)
    {
        text = text.Trim();
        string name = context.Name;
        if (text == "inherit" && context.Css)
        {
            Node parent = context.Target.Parent;
            text = _next.TryGetValue(parent.Index, out SmilOverride? above) && above.Properties?.GetValueOrDefault(name) is { } shown ? shown : Underlying(parent, name);
        }

        if (IsColor(name))
        {
            if (text.Equals("currentcolor", StringComparison.OrdinalIgnoreCase)
                || (text.Contains('\\') && text.Length <= 256 && CssColor.TryParse(CssTree.ParseComponentValueList(text).Values, out CssColor escaped, ColorParseOptions.Default) && escaped.IsCurrentColor))
            {
                text = name == "color" ? Underlying(context.Target.Parent, "color")
                    : _next.TryGetValue(context.Target.Index, out SmilOverride? own) && own.Properties?.GetValueOrDefault("color") is { } color ? color : Underlying(context.Target, "color");
            }

            if (text.Equals("none", StringComparison.OrdinalIgnoreCase) || text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
            {
                return name is "fill" or "stroke" ? SmilValue.Keyword(text) : null;
            }

            if (text.Length > 256 || !CssColor.TryParse(CssTree.ParseComponentValueList(text).Values, out CssColor parsed, ColorParseOptions.Default) || parsed.IsCurrentColor)
            {
                return null;
            }

            var c = SvgSerializer.ToColorValue(in parsed, dark: false);
            return SmilValueMath.Color(c.R * 255.0, c.G * 255.0, c.B * 255.0, c.A);
        }

        // The path attribute of a textPath (SVG 2 section 11.8.2) holds path data as d does, and moves segment by segment as d does.
        if (name is "d" or "path")
        {
            if (text == "inherit")
            {
                text = Underlying(context.Target.Parent, name).Trim();
            }

            // The property writes path data as a function of a string.
            if (text.Length >= 8 && text.StartsWith("path(", StringComparison.OrdinalIgnoreCase) && text[^1] == ')')
            {
                text = text[5..^1].Trim().Trim('"', '\'');
            }

            return PathValue(text);
        }

        if (IsNumeric(name))
        {
            // CSS Values 4: a calculation of one term is that term, and a sum of lengths is their length here.
            if (text.StartsWith("calc(", StringComparison.OrdinalIgnoreCase) && text[^1] == ')')
            {
                text = text[5..^1].Trim();
                if (Sum(text, context) is { } total)
                {
                    return total;
                }
            }

            if (SmilValueMath.TryNumbers(text, out double[] numbers, out string[] units))
            {
                // Opacities are numbers or percentages (CSS Color 4 section 13): a length leaves the animation without effect.
                if (name.EndsWith("opacity", StringComparison.Ordinal) && Array.Exists(units, static u => u is not ("" or "%")))
                {
                    return null;
                }

                // SVG 2 and Filter Effects 1 "number-optional-number": one number stands for both.
                if (numbers.Length == 1 && name is "stdDeviation" or "order" or "kernelUnitLength" or "radius" or "baseFrequency")
                {
                    (numbers, units) = ([numbers[0], numbers[0]], [units[0], units[0]]);
                }

                return SmilValueMath.Numbers(numbers, units);
            }

            return text is "auto" or "none" or "normal" or "initial" or "auto-start-reverse" || (text.Length == 0 && name == "points") ? SmilValue.Keyword(text) : null;
        }

        return SmilValue.Keyword(text);
    }

    // Terms joined by + or -, which calc() requires white space around.
    private SmilValue? Sum(string text, in ValueContext context)
    {
        string[] parts = text.Split((char[]?)null, 64, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || parts.Length % 2 == 0)
        {
            return null;
        }

        double total = 0;
        for (int i = 0; i < parts.Length; i += 2)
        {
            if ((i > 0 && parts[i - 1] is not ("+" or "-")) || !SmilValueMath.TryNumbers(parts[i], out double[] v, out string[] u) || v.Length != 1)
            {
                return null;
            }

            double term = v[0] * Scale(u[0], context.Target, context.Name);
            total += i > 0 && parts[i - 1] == "-" ? -term : term;
        }

        return SmilValueMath.Numbers([total], [string.Empty]);
    }

    private static SmilValue? PathValue(string text)
    {
        if (text.Length == 0 || text == "none")
        {
            return SmilValue.Keyword(text);
        }

        if (text.Length > SmilSyntax.MaxText || !PathDataParser.Parse(text, new PathBuffer(), 0, 0, out _))
        {
            return null;
        }

        var numbers = new List<double>();
        var letters = new List<string>();
        foreach ((char letter, double[] arguments) in RecursiveAI.OneHtml.Css.SvgPathCommands.Absolute(text))
        {
            letters.Add(char.ToString(letter));
            numbers.AddRange(arguments);
        }

        List<RecursiveAI.OneHtml.Css.SvgPathCommands.Command> written = RecursiveAI.OneHtml.Css.SvgPathCommands.Read(text, absolute: false);
        var relative = new bool[letters.Count];
        for (int i = 0; i < relative.Length && i < written.Count; i++)
        {
            relative[i] = char.IsAsciiLetterLower(written[i].Letter);
        }

        // The text stays as written: a value that is shown and not mixed is shown verbatim.
        return new SmilValue { Numbers = [.. numbers], Units = [.. letters], Relative = relative, Type = SmilType.Path, Text = text };
    }

    // Lengths in different units are compared as user units (SVG 2 section 4 "units").
    private void Unify(Node target, string name, List<SmilValue> values)
    {
        SmilValue? first = null;
        bool differ = false;
        foreach (SmilValue v in values)
        {
            if (v.Type == SmilType.Numbers)
            {
                first ??= v;
                differ |= first.Numbers!.Length == v.Numbers!.Length && !SmilValueMath.Matches(first, v);
            }
        }

        // A dash pattern repeats until both have the same length (SVG 2 section 13.5.6).
        if (name == "stroke-dasharray" && first is not null)
        {
            Repeat(values);
        }

        if (!differ)
        {
            return;
        }

        for (int i = 0; i < values.Count; i++)
        {
            SmilValue v = values[i];
            if (v.Type == SmilType.Numbers)
            {
                var numbers = new double[v.Numbers!.Length];
                var units = new string[numbers.Length];
                for (int k = 0; k < numbers.Length; k++)
                {
                    numbers[k] = v.Numbers[k] * Scale(v.Units![k], target, name);
                    units[k] = string.Empty;
                }

                values[i] = SmilValueMath.Numbers(numbers, units);
            }
        }
    }

    private static void Repeat(List<SmilValue> values)
    {
        int length = 1;
        foreach (SmilValue v in values)
        {
            if (v.Type == SmilType.Numbers)
            {
                int a = length, b = v.Numbers!.Length;
                while (b != 0)
                {
                    (a, b) = (b, a % b);
                }

                long multiple = (long)length / a * v.Numbers.Length;
                if (multiple > 256)
                {
                    return;
                }

                length = (int)multiple;
            }
        }

        for (int i = 0; i < values.Count; i++)
        {
            SmilValue v = values[i];
            if (v.Type == SmilType.Numbers && v.Numbers!.Length != length)
            {
                var numbers = new double[length];
                var units = new string[length];
                for (int k = 0; k < length; k++)
                {
                    numbers[k] = v.Numbers[k % v.Numbers.Length];
                    units[k] = v.Units![k % v.Numbers.Length];
                }

                values[i] = SmilValueMath.Numbers(numbers, units);
            }
        }
    }

    private double Scale(string unit, Node target, string name)
    {
        switch (unit)
        {
            case "in": return 96;
            case "cm": return 96 / 2.54;
            case "mm": return 96 / 25.4;
            case "q": return 96 / 101.6;
            case "pt": return 96.0 / 72;
            case "pc": return 16;
            case "rem": return 16;
            case "rad": return 180 / Math.PI;
            case "grad": return 0.9;
            case "turn": return 360;
            case "em" or "ex":
                double size = !_styles.IsNull ? _styles.GetStyle(target).FontSizePx : 16;
                return unit == "em" ? size : size / 2;
            case "%":
                Viewport(target, out double w, out double h);
                bool horizontal = name is "x" or "cx" or "width" or "rx" or "x1" or "x2" or "fx" or "dx";
                bool vertical = name is "y" or "cy" or "height" or "ry" or "y1" or "y2" or "fy" or "dy";
                return (horizontal ? w : vertical ? h : Math.Sqrt(((w * w) + (h * h)) / 2)) / 100;
            default: return 1;
        }
    }

    // SVG 2 section 8.2: percentages are of the nearest viewport, which the view box sizes when there is one.
    private static void Viewport(Node target, out double width, out double height)
    {
        width = 300;
        height = 150;
        for (Node n = target.Parent; !n.IsNull && IsSvg(n); n = n.Parent)
        {
            if (n.LocalName == "svg")
            {
                if (n.GetAttribute("viewBox") is { } box && SmilValueMath.TryNumbers(box, out double[] v, out _) && v.Length == 4)
                {
                    (width, height) = (v[2], v[3]);
                }
                else
                {
                    SvgSerializer.ReadSize(n, out double w, out double h, out _);
                    (width, height) = (double.IsFinite(w) ? w : 300, double.IsFinite(h) ? h : 150);
                }

                return;
            }
        }
    }

    // ------------------------------------------------------------------ composition

    private string? Compose(Node target, string name, bool css, List<Layer> layers)
    {
        var context = new ValueContext(target, name, css);
        string? written = css ? Underlying(target, name) : name == "href" ? Href(target) : target.GetAttribute(name);
        written ??= Unwritten(name);
        SmilValue? current = written is null ? null : Parse(written, in context);
        List<string>? transforms = null;
        bool shown = false;
        foreach (Layer layer in layers)
        {
            SmilElement e = layer.Element;
            if (e.Kind == SmilKind.Transform)
            {
                if (Transform(layer) is not { } t)
                {
                    continue;
                }

                // SMIL Animation 3.3 "by animation": with neither values, from nor to it is additive by itself.
                bool byOnly = e.Node.HasAttribute("by") && !e.Node.HasAttribute("from") && !e.Node.HasAttribute("to") && !e.Node.HasAttribute("values");
                if (e.Node.GetAttribute("additive")?.Trim() != "sum" && !byOnly)
                {
                    transforms = [];
                }
                else
                {
                    transforms ??= written is null ? [] : [written];
                }

                transforms.Add(t.Text);
                shown = true;
                continue;
            }

            if (e.Kind == SmilKind.Set)
            {
                if (e.Node.GetAttribute("to") is { } to && Parse(to, in context) is { } set)
                {
                    current = set;
                    shown = true;
                }

                continue;
            }

            // An animate element on a transform list only steps through it; interpolation is animateTransform's.
            if (Animate(layer, current, in context) is { } value)
            {
                current = value;
                shown = true;
            }
        }

        if (transforms is not null)
        {
            return string.Join(' ', transforms);
        }

        if (!shown || current is null)
        {
            return null;
        }

        if (current.Type == SmilType.Numbers && IsInteger(name))
        {
            var rounded = new double[current.Numbers!.Length];
            for (int i = 0; i < rounded.Length; i++)
            {
                rounded[i] = Math.Round(current.Numbers[i], MidpointRounding.AwayFromZero);
            }

            current = SmilValueMath.Numbers(rounded, current.Units!);
        }

        return current.Text;
    }

    // SVG 2: what a geometry attribute that is not written stands for, which is where an animation from the underlying value starts.
    private static string? Unwritten(string name) => name switch
    {
        "x" or "y" or "cx" or "cy" or "r" or "width" or "height" or "x1" or "y1" or "x2" or "y2" or "refX" or "refY" or "dx" or "dy" or "offset"
            or "startOffset" or "fr" or "orient" => "0",
        "markerWidth" or "markerHeight" => "3",
        "preserveAlpha" => "false",
        _ => null,
    };

    // One animate element: its own values at its time, then accumulated, then added to what is under it (SMIL Animation 3.3).
    private SmilValue? Animate(in Layer layer, SmilValue? under, in ValueContext context)
    {
        Node n = layer.Element.Node;
        string? from = n.GetAttribute("from"), to = n.GetAttribute("to"), by = n.GetAttribute("by");
        var values = new List<SmilValue>();
        bool toAnimation = false, byAnimation = false;
        if (n.GetAttribute("values") is { } list)
        {
            if (SmilSyntax.Values(list) is not { } items)
            {
                return null;
            }

            foreach (string item in items)
            {
                if (Parse(item, in context) is not { } v)
                {
                    return null;
                }

                values.Add(v);
            }
        }
        else
        {
            SmilValue? f = from is null ? null : Parse(from, in context);
            if (from is not null && f is null)
            {
                return null;
            }

            if (to is not null)
            {
                if (Parse(to, in context) is not { } t)
                {
                    return null;
                }

                if (f is null)
                {
                    toAnimation = true;
                    // In steps with key times there are two values, the underlying one and the one given.
                    if (under is not null && (n.GetAttribute("calcMode")?.Trim() != "discrete" || n.GetAttribute("keyTimes")?.Contains(';') == true))
                    {
                        values.Add(under);
                    }
                }
                else
                {
                    values.Add(f);
                }

                values.Add(t);
            }
            else if (by is not null)
            {
                if (Parse(by, in context) is not { } b || b.Numbers is null)
                {
                    return null;
                }

                if (f is null)
                {
                    byAnimation = true;
                    values.Add(SmilValueMath.Combine(b, 0, b, 0));
                    values.Add(b);
                }
                else
                {
                    Pair(context.Target, context.Name, ref f, ref b);
                    if (!SmilValueMath.Matches(f, b))
                    {
                        return null;
                    }

                    values.Add(f);
                    values.Add(SmilValueMath.Combine(f, 1, b, 1));
                }
            }
        }

        if (values.Count == 0)
        {
            return null;
        }

        Unify(context.Target, context.Name, values);
        if (Interpolate(n, values, layer.Progress, "linear") is not { } result)
        {
            return null;
        }

        if (toAnimation)
        {
            return result;
        }

        if (layer.Iteration > 0 && n.GetAttribute("accumulate")?.Trim() == "sum")
        {
            SmilValue last = values[^1];
            if (SmilValueMath.Matches(result, last))
            {
                result = SmilValueMath.Combine(result, 1, last, layer.Iteration);
            }
        }

        if (byAnimation || n.GetAttribute("additive")?.Trim() == "sum")
        {
            SmilValue? below = under;
            if (below is not null)
            {
                Pair(context.Target, context.Name, ref below, ref result);
            }

            if (below is not null && SmilValueMath.Matches(below, result))
            {
                result = SmilValueMath.Combine(below, 1, result, 1);
            }
            else if (context.Name is "d" or "path" && (byAnimation || result.Type != SmilType.Path))
            {
                return null; // path data that cannot be added leaves what is under it
            }
        }

        return result;
    }

    private void Pair(Node target, string name, ref SmilValue a, ref SmilValue b)
    {
        var both = new List<SmilValue> { a, b };
        Unify(target, name, both);
        (a, b) = (both[0], both[1]);
    }

    // SMIL Animation 3.3 "calcMode, keyTimes and keySplines". Null when the lists do not fit the values, which voids the animation.
    private static SmilValue? Interpolate(Node n, List<SmilValue> values, double progress, string mode)
    {
        string? given = n.GetAttribute("calcMode")?.Trim();
        mode = given is "discrete" or "linear" or "paced" or "spline" ? given : mode;
        int count = values.Count;
        bool mixes = true;
        for (int i = 1; i < count; i++)
        {
            mixes &= SmilValueMath.Matches(values[i - 1], values[i]);
        }

        if (!mixes)
        {
            // Without calcMode=discrete two such values change once the middle is passed, as browsers do.
            if (mode != "discrete" && count == 2 && !n.HasAttribute("keyTimes") && values[0].Text is "true" or "false")
            {
                return values[progress > 0.5 ? 1 : 0];
            }

            mode = "discrete";
        }

        if (!TryKeys(n, count, mode, out double[]? times, out double[][]? splines))
        {
            return null;
        }

        if (mode == "discrete")
        {
            return values[Step(times, count, progress)];
        }

        if (count == 1)
        {
            return values[0];
        }

        if (mode == "paced")
        {
            var lengths = new double[count - 1];
            double total = 0;
            for (int i = 0; i < lengths.Length; i++)
            {
                total += lengths[i] = SmilValueMath.Distance(values[i], values[i + 1]);
            }

            if (total > 0)
            {
                double at = progress * total;
                int i = 0;
                while (i < lengths.Length - 1 && (at > lengths[i] || lengths[i] == 0))
                {
                    at -= lengths[i++];
                }

                return Mix(values[i], values[i + 1], lengths[i] > 0 ? at / lengths[i] : 0);
            }
        }

        Segment(times, splines, count, progress, out int segment, out double local);
        return Mix(values[segment], values[segment + 1], local);
    }

    private static SmilValue Mix(SmilValue a, SmilValue b, double t) =>
        t <= 0 ? a : t >= 1 ? b : SmilValueMath.Combine(a, 1 - t, b, t);

    private static bool TryKeys(Node n, int count, string mode, out double[]? times, out double[][]? splines)
    {
        times = null;
        splines = null;
        if (mode != "paced" && n.GetAttribute("keyTimes") is { } keys)
        {
            if (SmilSyntax.Fractions(keys) is not { } k || k.Length != count || k[0] != 0 || (mode != "discrete" && count > 1 && k[^1] != 1))
            {
                return false;
            }

            for (int i = 1; i < k.Length; i++)
            {
                if (k[i] < k[i - 1])
                {
                    return false;
                }
            }

            times = k;
        }

        if (mode == "spline")
        {
            if (n.GetAttribute("keySplines") is not { } text || SmilSyntax.Splines(text) is not { } s || s.Length != Math.Max(1, count - 1))
            {
                return false;
            }

            splines = s;
        }

        return true;
    }

    private static int Step(double[]? times, int count, double progress)
    {
        if (times is null)
        {
            return Math.Clamp((int)Math.Floor((progress * count) + 1e-9), 0, count - 1);
        }

        int i = 0;
        while (i + 1 < count && times[i + 1] <= progress + 1e-9)
        {
            i++;
        }

        return i;
    }

    // The pair of values a progress lies between and how far from the first to the second it is.
    private static void Segment(double[]? times, double[][]? splines, int count, double progress, out int segment, out double local)
    {
        if (times is null)
        {
            double at = progress * (count - 1);
            segment = Math.Clamp((int)Math.Floor(at), 0, count - 2);
            local = at - segment;
        }
        else
        {
            segment = 0;
            while (segment < count - 2 && times[segment + 1] <= progress)
            {
                segment++;
            }

            double span = times[segment + 1] - times[segment];
            local = span > 0 ? (progress - times[segment]) / span : 1;
        }

        local = Math.Clamp(local, 0, 1);
        if (splines is not null)
        {
            local = Spline(splines[segment], local);
        }
    }

    // The y of the cubic Bezier from (0,0) to (1,1) with control points (s[0],s[1]) and (s[2],s[3]) at a given x.
    private static double Spline(double[] s, double x)
    {
        double low = 0, high = 1;
        for (int i = 0; i < 52; i++)
        {
            double mid = (low + high) / 2;
            if (Bezier(s[0], s[2], mid) < x)
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return Bezier(s[1], s[3], (low + high) / 2);

        static double Bezier(double a, double b, double t) => (3 * (1 - t) * (1 - t) * t * a) + (3 * (1 - t) * t * t * b) + (t * t * t);
    }

    // SVG 2 and Transforms 1: the parameters of one transform function, filled out to their full number.
    private static SmilValue? TransformValue(string kind, string text)
    {
        if (!SmilValueMath.TryNumbers(text, out double[] v, out string[] units))
        {
            return null;
        }

        foreach (string unit in units)
        {
            if (unit.Length != 0)
            {
                return null;
            }
        }

        double[]? filled = (kind, v.Length) switch
        {
            ("translate", 1) => [v[0], 0],
            ("scale", 1) => [v[0], v[0]],
            ("translate" or "scale", 2) or ("rotate", 3) or ("skewX" or "skewY", 1) => v,
            ("rotate", 1) => [v[0], 0, 0],
            _ => null,
        };
        return filled is null ? null : SmilValueMath.Transform(kind, filled);
    }

    // The function an animateTransform element shows at its time, accumulated; adding to what is under it is the caller's.
    private static SmilValue? Transform(in Layer layer)
    {
        Node n = layer.Element.Node;
        string kind = n.GetAttribute("type")?.Trim() ?? "translate";
        if (kind is not ("translate" or "scale" or "rotate" or "skewX" or "skewY"))
        {
            return null;
        }

        string? from = n.GetAttribute("from"), to = n.GetAttribute("to"), by = n.GetAttribute("by");
        var values = new List<SmilValue>();
        if (n.GetAttribute("values") is { } list)
        {
            if (SmilSyntax.Values(list) is not { } items)
            {
                return null;
            }

            foreach (string item in items)
            {
                if (TransformValue(kind, item) is not { } v)
                {
                    return null;
                }

                values.Add(v);
            }
        }
        else
        {
            SmilValue? f = from is null ? null : TransformValue(kind, from);
            SmilValue? last = to is not null ? TransformValue(kind, to) : by is not null ? TransformValue(kind, by) : null;
            if (last is null || (from is not null && f is null))
            {
                return null;
            }

            // Without from, the animation starts from the function that does nothing.
            f ??= SmilValueMath.Transform(kind, kind == "scale" && to is not null ? [1, 1] : new double[last.Numbers!.Length]);
            values.Add(f);
            values.Add(to is null && from is not null ? SmilValueMath.Combine(f, 1, last, 1) : last);
        }

        if (values.Count == 0 || Interpolate(n, values, layer.Progress, "linear") is not { } result)
        {
            return null;
        }

        if (layer.Iteration > 0 && n.GetAttribute("accumulate")?.Trim() == "sum")
        {
            result = SmilValueMath.Combine(result, 1, values[^1], layer.Iteration);
        }

        return result;
    }

    // ------------------------------------------------------------------ motion

    private string? Motion(Node target, List<Layer> layers)
    {
        string? all = null;
        foreach (Layer layer in layers)
        {
            if (Motion(layer) is { } one)
            {
                all = layer.Element.Node.GetAttribute("additive")?.Trim() == "sum" && all is not null ? all + " " + one : one;
            }
        }

        return all;
    }

    // SVG 2 section 9.3.1: d is a property, so the path a style rule gives replaces the attribute's.
    private string? StyledPath(Node path) =>
        !_styles.IsNull && _styles.GetStyle(path) is { } style && style.IsDeclared("d") && style.GetValue("d") is { IsInitial: false } d
            ? SvgSerializer.PathAttribute(d.Text)
            : null;

    // SVG Animations 2 "the animateMotion element": the point and direction at this time, as a transform.
    private string? Motion(in Layer layer)
    {
        Node n = layer.Element.Node;
        string? data = null;
        for (Node child = n.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if (IsSvg(child) && child.LocalName == "mpath")
            {
                Node path = Referenced(_document!, Href(child));
                data = path.IsNull || !IsSvg(path) ? string.Empty : Of(path)?.Attributes?.GetValueOrDefault("d") ?? StyledPath(path) ?? path.GetAttribute("d") ?? string.Empty;
                break;
            }
        }

        data ??= n.GetAttribute("path");
        var buffer = new PathBuffer();
        var points = new List<(double X, double Y)>();
        if (data is not null)
        {
            if (data.Length > SmilSyntax.MaxText || data.Length == 0)
            {
                return null;
            }

            // SVG 2 section 9.5.4: a path is used up to its first error.
            PathDataParser.Parse(data, buffer, 0, 0, out _);
            if (buffer.VerbCount == 0 || buffer.CoordCount < 2)
            {
                return null;
            }

            ReadOnlySpan<byte> verbs = buffer.Verbs;
            ReadOnlySpan<float> coords = buffer.Coords;
            int at = 0;
            (double X, double Y) start = default;
            string? calc = n.GetAttribute("calcMode")?.Trim();
            foreach (byte verb in verbs)
            {
                int size = (PathVerb)verb switch { PathVerb.Move or PathVerb.Line => 2, PathVerb.Quad => 4, PathVerb.Cubic => 6, _ => 0 };
                if (size > 0)
                {
                    at += size;
                    points.Add((coords[at - 2], coords[at - 1]));
                    if ((PathVerb)verb == PathVerb.Move)
                    {
                        start = points[^1];
                    }
                }
                else if ((PathVerb)verb == PathVerb.Close && calc == "discrete")
                {
                    points.Add(start);
                }
            }
        }
        else
        {
            var texts = new List<string>();
            string? from = n.GetAttribute("from"), to = n.GetAttribute("to"), by = n.GetAttribute("by");
            if (n.GetAttribute("values") is { } list)
            {
                if (SmilSyntax.Values(list) is not { } items)
                {
                    return null;
                }

                texts = items;
            }
            else if (to is not null)
            {
                texts.Add(from ?? "0,0");
                texts.Add(to);
            }
            else if (by is not null)
            {
                texts.Add(from ?? "0,0");
                texts.Add(by);
            }

            foreach (string text in texts)
            {
                if (!SmilValueMath.TryNumbers(text, out double[] p, out _) || p.Length != 2)
                {
                    return null;
                }

                points.Add((p[0], p[1]));
            }

            if (by is not null && to is null && !n.HasAttribute("values") && points.Count == 2)
            {
                points[1] = (points[0].X + points[1].X, points[0].Y + points[1].Y);
            }

            for (int i = 0; i < points.Count; i++)
            {
                if (i == 0)
                {
                    buffer.MoveTo((float)points[0].X, (float)points[0].Y);
                }
                else
                {
                    buffer.LineTo((float)points[i].X, (float)points[i].Y);
                }
            }
        }

        if (points.Count == 0 || points.Count > SmilSyntax.MaxList)
        {
            return null;
        }

        double total = OffsetMotion.Measure(buffer, out _);
        string? given = n.GetAttribute("calcMode")?.Trim();
        string mode = given is "discrete" or "linear" or "spline" ? given : "paced";
        double[]? keyPoints = null;
        // keyPoints with keyTimes place the object in every mode, `paced` (the default) included, as browsers do.
        if (n.GetAttribute("keyPoints") is { } kp && n.HasAttribute("keyTimes"))
        {
            keyPoints = SmilSyntax.Fractions(kp);
            if (keyPoints is null)
            {
                return null;
            }
        }

        double distance;
        (double X, double Y)? vertex = null;
        if (keyPoints is not null)
        {
            if (!TryKeys(n, keyPoints.Length, mode == "paced" ? "linear" : mode, out double[]? times, out double[][]? splines) || times is null)
            {
                return null;
            }

            if (mode == "discrete" || keyPoints.Length == 1)
            {
                distance = keyPoints[Step(times, keyPoints.Length, layer.Progress)] * total;
            }
            else
            {
                Segment(times, splines, keyPoints.Length, layer.Progress, out int s, out double local);
                distance = (keyPoints[s] + ((keyPoints[s + 1] - keyPoints[s]) * local)) * total;
            }
        }
        else if (mode == "paced" || points.Count == 1)
        {
            distance = layer.Progress * total;
        }
        else
        {
            // The values are the vertices: each pair takes its share of the time, whatever its length.
            if (!TryKeys(n, points.Count, mode, out double[]? times, out double[][]? splines))
            {
                return null;
            }

            int s;
            double local = 0;
            if (mode == "discrete")
            {
                s = Step(times, points.Count, layer.Progress);
                vertex = points[s]; // the chords below are not the lengths of curves
            }
            else
            {
                Segment(times, splines, points.Count, layer.Progress, out s, out local);
            }

            double before = 0, length = 0;
            for (int i = 0; i <= s && i + 1 < points.Count; i++)
            {
                before += length;
                length = Math.Sqrt(Math.Pow(points[i + 1].X - points[i].X, 2) + Math.Pow(points[i + 1].Y - points[i].Y, 2));
            }

            distance = s + 1 >= points.Count ? total : before + (length * local);
        }

        OffsetMotion.Sample(buffer, distance, out double x, out double y, out double dx, out double dy);
        if (vertex is { } corner)
        {
            (x, y) = corner;
        }
        if (layer.Iteration > 0 && n.GetAttribute("accumulate")?.Trim() == "sum")
        {
            OffsetMotion.Sample(buffer, total, out double ex, out double ey, out _, out _);
            x += ex * layer.Iteration;
            y += ey * layer.Iteration;
        }

        string? rotate = n.GetAttribute("rotate")?.Trim();
        double angle = 0;
        if (rotate is "auto" or "auto-reverse")
        {
            angle = Math.Atan2(dy, dx) * 180 / Math.PI;
            angle += rotate == "auto-reverse" ? 180 : 0;
        }
        else if (rotate is not null && SmilSyntax.TryNumber(rotate, out double fixedAngle))
        {
            angle = fixedAngle;
        }

        string move = string.Create(CultureInfo.InvariantCulture, $"translate({SmilValueMath.Format(x)} {SmilValueMath.Format(y)})");
        return angle == 0 ? move : move + " rotate(" + SmilValueMath.Format(angle) + ")";
    }
}
