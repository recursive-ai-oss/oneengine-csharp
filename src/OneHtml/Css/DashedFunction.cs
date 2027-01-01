using System;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>A parameter of an <c>@function</c>: its name, the type its value must match (null for any) and its default.</summary>
internal sealed record FunctionParameter(string Name, RegisteredProperty? Type, ComponentValueList? Default);

/// <summary>A valid <c>@function</c> rule (CSS Mixins 1 "Defining Custom Functions").</summary>
internal sealed class FunctionRule
{
    public required string Name { get; init; }

    public required FunctionParameter[] Parameters { get; init; }

    public RegisteredProperty? Returns { get; init; }

    public required CssNode Node { get; init; }

    public required Stylesheet Sheet { get; init; }

    public StyleOrigin Origin { get; init; }

    public int Layer { get; init; }

    /// <summary>The number of the shadow tree whose sheet holds the rule, or -1; names are tree-scoped.</summary>
    public int ScopeRoot { get; init; } = -1;

    /// <summary>The <c>@container</c> rules of the body, by where their prelude starts.</summary>
    public Dictionary<int, ContainerCondition>? Containers { get; init; }

    // The custom properties of the calling element the body and defaults may read, computed once.
    internal HashSet<string>? Free;

    /// <summary>The rule as written, to tell whether a restyle sees the same function.</summary>
    public string Text => Node.Prelude.Raw.ToString() + "{" + Node.BlockValues.Raw.ToString() + "}";
}

/// <summary>What one value's substitution shares among the functions it calls: the calls under way, the cycles found and the work left.</summary>
internal sealed class FunctionCalls
{
    public const int MaxDepth = 32;
    public const int MaxCalls = 256;

    public List<FunctionRule> Stack { get; } = [];

    public HashSet<FunctionRule> Cyclic { get; } = [];

    public int Calls;
}

/// <summary>
/// The <c>&lt;dashed-function&gt;</c> arbitrary substitution function: <c>@function</c> preludes, argument splitting, and the evaluation of a
/// body as a style rule of a hypothetical child of the calling element (CSS Mixins 1 "Evaluating Custom Functions").
/// </summary>
internal static class DashedFunction
{
    public static bool Is(TokenRange r, int i) =>
        r.Kind(i) == CssTokenKind.Function && r.Name(i, out _) is { Length: > 2 } name && name[0] == '-' && name[1] == '-';

    public static bool Contains(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (Is(r, i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The arguments of a call, separated by commas at the top level: each trimmed, a whole <c>{}</c> block standing for its content, and an
    /// empty last one dropped.
    /// </summary>
    public static List<TokenRange> Arguments(TokenRange args)
    {
        var list = new List<TokenRange>();
        int from = args.From;
        for (int i = args.From; ; i = args.Next(i))
        {
            if (i < args.To && args.Kind(i) != CssTokenKind.Comma)
            {
                continue;
            }

            TokenRange part = Unwrap(args.Sub(from, Math.Min(i, args.To)).Trim());
            if (i >= args.To)
            {
                if (from < args.To && args.SkipWs(from) < args.To)
                {
                    list.Add(part);
                }

                return list;
            }

            list.Add(part);
            from = i + 1;
        }
    }

    private static TokenRange Unwrap(TokenRange part) =>
        !part.IsEmpty && part.Kind(part.From) == CssTokenKind.LeftBrace && part.Next(part.From) == part.To
            ? part.Sub(part.From + 1, part.Close(part.From)).Trim()
            : part;

    /// <summary>
    /// Whether the arguments of a call are well formed: none, or comma-separated values that are each something, a <c>{}</c> block being a whole
    /// argument with something in it, with no <c>!</c>, <c>;</c> or unmatched closing bracket.
    /// </summary>
    public static bool IsValidSyntax(TokenRange args)
    {
        if (args.SkipWs(args.From) >= args.To)
        {
            return true;
        }

        bool block = false, other = false;
        for (int i = args.From; i < args.To; i = args.Next(i))
        {
            CssTokenKind k = args.Kind(i);
            if (k == CssTokenKind.Comma)
            {
                if (!block && !other)
                {
                    return false;
                }

                block = other = false;
                continue;
            }

            if (IsForbidden(args, i))
            {
                return false;
            }

            if (k == CssTokenKind.LeftBrace)
            {
                if (block || other || !HasContent(args.Sub(i + 1, args.Close(i))))
                {
                    return false;
                }

                block = true;
            }
            else if (k != CssTokenKind.Whitespace)
            {
                // A named argument needs a value after its colon (CSS Mixins 1, calling a custom function).
                if (block || (!other && k == CssTokenKind.Ident && IsNameWithoutValue(args, i)))
                {
                    return false;
                }

                other = true;
            }
        }

        return block || other;
    }

    // "--name:" with nothing before the next argument.
    private static bool IsNameWithoutValue(TokenRange args, int name)
    {
        int colon = args.SkipWs(name + 1);
        if (colon >= args.To || args.Kind(colon) != CssTokenKind.Colon || !args.IdentString(name).StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        int value = args.SkipWs(colon + 1);
        return value >= args.To || args.Kind(value) == CssTokenKind.Comma;
    }

    private static bool IsForbidden(TokenRange r, int i) =>
        r.Kind(i) is CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.Semicolon
            or CssTokenKind.RightBrace or CssTokenKind.RightBracket or CssTokenKind.RightParen
        || r.IsDelim(i, '!');

    private static bool HasContent(TokenRange block)
    {
        for (int i = block.From; i < block.To; i = block.Next(i))
        {
            if (block.Kind(i) is not CssTokenKind.Semicolon && IsForbidden(block, i))
            {
                return false;
            }
        }

        return block.SkipWs(block.From) < block.To;
    }

    /// <summary>
    /// The name, parameters and return type of <c>@function --name(&lt;function-parameter&gt;#?) [returns &lt;css-type&gt;]?</c>; false when the
    /// rule is invalid.
    /// </summary>
    public static bool TryParsePrelude(TokenRange prelude, out string name, out FunctionParameter[] parameters, out RegisteredProperty? returns)
    {
        name = string.Empty;
        parameters = [];
        returns = null;
        TokenRange p = prelude.Trim();
        if (p.IsEmpty || !Is(p, p.From))
        {
            return false;
        }

        name = p.Name(p.From, out _).ToString();
        TokenRange inner = p.Inner(p.From);
        var list = new List<FunctionParameter>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int from = inner.From;
        for (int i = inner.From; ; i = inner.Next(i))
        {
            if (i < inner.To && inner.Kind(i) != CssTokenKind.Comma)
            {
                continue;
            }

            TokenRange part = inner.Sub(from, Math.Min(i, inner.To)).Trim();
            if (part.IsEmpty)
            {
                // Nothing at all, or a trailing comma.
                if (i < inner.To)
                {
                    return false;
                }
            }
            else if (!TryParseParameter(part, out FunctionParameter? parameter) || !seen.Add(parameter!.Name) || list.Count >= FunctionCalls.MaxCalls)
            {
                return false;
            }
            else
            {
                list.Add(parameter);
            }

            if (i >= inner.To)
            {
                break;
            }

            from = i + 1;
        }

        parameters = [.. list];
        int after = p.SkipWs(p.Next(p.From));
        if (after >= p.To)
        {
            return true;
        }

        return p.IsIdent(after, "returns") && TryParseType(p.Sub(after + 1, p.To).Trim(), out returns);
    }

    private static bool TryParseParameter(TokenRange part, out FunctionParameter? parameter)
    {
        parameter = null;
        if (part.Kind(part.From) != CssTokenKind.Ident || part.IdentString(part.From) is not { Length: > 2 } name || !name.StartsWith("--", StringComparison.Ordinal))
        {
            return false;
        }

        int colon = part.From + 1;
        while (colon < part.To && part.Kind(colon) != CssTokenKind.Colon)
        {
            colon = part.Next(colon);
        }

        TokenRange written = part.Sub(part.From + 1, Math.Min(colon, part.To)).Trim();
        RegisteredProperty? type = null;
        if (!written.IsEmpty && !TryParseType(written, out type))
        {
            return false;
        }

        ComponentValueList? value = null;
        if (colon < part.To)
        {
            TokenRange d = Unwrap(part.Sub(colon + 1, part.To).Trim());
            ComponentValueList tokens = CssTree.ParseComponentValueList(d.RawText()).Values;
            if (!VarSubstitution.IsValidSyntax(tokens))
            {
                return false;
            }

            // A default that nothing has to be substituted into must match the type as written.
            if (type is { IsUniversal: false } && !VarSubstitution.ContainsSubstitution(tokens) && CssWideKeywords.Detect(tokens) == CssWideKeyword.None
                && type.Compute(d.RawText(), LengthContext.Default) is null)
            {
                return false;
            }

            value = tokens;
        }

        parameter = new FunctionParameter(name, type, value);
        return true;
    }

    // <css-type>: one <syntax-component>, or type(<syntax>).
    private static bool TryParseType(TokenRange written, out RegisteredProperty? type)
    {
        type = null;
        if (written.IsEmpty)
        {
            return false;
        }

        if (written.IsFunction(written.From, "type"))
        {
            return written.Next(written.From) == written.To && RegisteredProperty.TryCreateType(written.Inner(written.From).Trim().RawText(), out type);
        }

        string text = written.RawText();
        return !text.Contains('|', StringComparison.Ordinal) && text != "*" && RegisteredProperty.TryCreateType(text, out type);
    }

    /// <summary>
    /// The custom properties a call of <paramref name="rule"/> may read from the calling element, which orders the work on that element's custom
    /// properties and finds the cycles through a function: what the body, the defaults and the functions they call name with <c>var()</c>,
    /// other than their own parameters and locals.
    /// </summary>
    public static HashSet<string> FreeNames(FunctionRule rule, Func<string, int, FunctionRule?> find)
    {
        if (Volatile.Read(ref rule.Free) is { } known)
        {
            return known;
        }

        var free = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<FunctionRule> { rule };
        var work = new Stack<(FunctionRule Rule, HashSet<string> Hidden)>();
        work.Push((rule, []));
        var values = new List<ComponentValueList>();
        while (work.Count > 0)
        {
            (FunctionRule f, HashSet<string> hidden) = work.Pop();
            var own = new HashSet<string>(hidden, StringComparer.Ordinal);
            foreach (FunctionParameter p in f.Parameters)
            {
                own.Add(p.Name);
            }

            values.Clear();
            var nodes = new Stack<CssNode>();
            nodes.Push(f.Node);
            while (nodes.Count > 0)
            {
                foreach (CssNode child in nodes.Pop().Children)
                {
                    if (child.Kind == CssNodeKind.Declaration)
                    {
                        string n = child.Name;
                        if (n.StartsWith("--", StringComparison.Ordinal))
                        {
                            own.Add(n);
                        }

                        AddInherited(n, child.Value, free);
                        values.Add(child.Value);
                    }
                    else if (child.Kind == CssNodeKind.AtRule)
                    {
                        nodes.Push(child);
                    }
                }
            }

            foreach (FunctionParameter p in f.Parameters)
            {
                if (p.Default is { } d)
                {
                    AddInherited(p.Name, d, free);
                    values.Add(d);
                }
            }

            foreach (ComponentValueList value in values)
            {
                TokenRange r = TokenRange.Of(value);
                int conditionsEnd = 0;
                for (int i = r.From; i < r.To; i++)
                {
                    if (r.IsFunction(i, "if"))
                    {
                        conditionsEnd = Math.Max(conditionsEnd, r.Close(i));
                    }

                    if (i < conditionsEnd && r.Kind(i) == CssTokenKind.Ident && r.IdentString(i) is var asked && asked.StartsWith("--", StringComparison.Ordinal) && !own.Contains(asked))
                    {
                        free.Add(asked);
                    }
                    else if (r.IsFunction(i, "var"))
                    {
                        int at = r.SkipWs(i + 1);
                        if (at < r.Close(i) && r.Kind(at) == CssTokenKind.Ident && r.IdentString(at) is var read && !own.Contains(read))
                        {
                            free.Add(read);
                        }
                    }
                    else if (Is(r, i) && find(r.Name(i, out _).ToString(), f.ScopeRoot) is { } called && seen.Add(called))
                    {
                        work.Push((called, own));
                    }
                }
            }
        }

        Volatile.Write(ref rule.Free, free);
        return free;
    }

    // inherit and its like read the caller's property of the same name, a parameter's or a local's too.
    private static void AddInherited(string name, ComponentValueList value, HashSet<string> free)
    {
        if (CssWideKeywords.Detect(value) is not (CssWideKeyword.None or CssWideKeyword.Initial))
        {
            free.Add(name);
        }
    }

    /// <summary>Whether a value of the body reads the element itself, beyond its custom properties.</summary>
    public static bool ReadsElement(FunctionRule rule)
    {
        string text = rule.Text;
        return text.Contains("attr(", StringComparison.OrdinalIgnoreCase) || text.Contains("sibling-", StringComparison.OrdinalIgnoreCase)
            || text.Contains("random", StringComparison.OrdinalIgnoreCase);
    }

    // What the hypothetical element inherits: the values already computed for it (the arguments), then the calling element's, without the
    // names it declares and leaves guaranteed-invalid.
    private sealed class Inherited(IReadOnlyDictionary<string, string> caller, Dictionary<string, string> given, HashSet<string> hidden) : IReadOnlyDictionary<string, string>
    {
        public string this[string key] => TryGetValue(key, out string? v) ? v : throw new KeyNotFoundException(key);

        public IEnumerable<string> Keys => caller.Keys;

        public IEnumerable<string> Values => caller.Values;

        public int Count => caller.Count;

        public bool ContainsKey(string key) => TryGetValue(key, out _);

        public bool TryGetValue(string key, out string value)
        {
            if (given.TryGetValue(key, out value!))
            {
                return true;
            }

            if (!hidden.Contains(key))
            {
                return caller.TryGetValue(key, out value!);
            }

            value = string.Empty;
            return false;
        }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => caller.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private const string Result = "result";

    /// <summary>
    /// Evaluates a call: <paramref name="arguments"/> are the substituted argument texts (null where guaranteed-invalid). Null is the
    /// guaranteed-invalid value. <paramref name="tainted"/> names the caller's <c>attr()</c>-tainted properties and gains the ones made here.
    /// </summary>
    public static string? Evaluate(
        FunctionRule rule, List<(string? Text, bool Tainted)> arguments, IReadOnlyDictionary<string, string> caller, VarLimits limits, AttrScope attrs, HashSet<string>? tainted,
        out bool resultTainted, out bool overLimit)
    {
        resultTainted = false;
        overLimit = false;
        FunctionCalls calls = attrs.Functions ??= new FunctionCalls();
        int at = calls.Stack.IndexOf(rule);
        if (at >= 0)
        {
            for (; at < calls.Stack.Count; at++)
            {
                calls.Cyclic.Add(calls.Stack[at]);
            }

            return null;
        }

        if (arguments.Count > rule.Parameters.Length)
        {
            return null;
        }

        // A parameter without a default needs its argument.
        for (int i = arguments.Count; i < rule.Parameters.Length; i++)
        {
            if (rule.Parameters[i].Default is null)
            {
                return null;
            }
        }

        if (calls.Stack.Count >= FunctionCalls.MaxDepth || ++calls.Calls > FunctionCalls.MaxCalls)
        {
            overLimit = true;
            return null;
        }

        calls.Stack.Add(rule);
        try
        {
            var taint = tainted is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(tainted, StringComparer.Ordinal);
            var types = attrs.LocalTypes is null
                ? new Dictionary<string, RegisteredProperty?>(StringComparer.Ordinal)
                : new Dictionary<string, RegisteredProperty?>(attrs.LocalTypes, StringComparer.Ordinal);
            types.Remove(Result);
            var specified = new Dictionary<string, ComponentValueList>(StringComparer.Ordinal);
            var given = new Dictionary<string, string>(StringComparer.Ordinal);
            var hidden = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < rule.Parameters.Length; i++)
            {
                FunctionParameter p = rule.Parameters[i];
                types[p.Name] = p.Type;
                taint.Remove(p.Name);
                (string? text, bool fromAttr) = i < arguments.Count ? arguments[i] : default;
                if (text is not null && Typed(p.Type, text) is { } typed)
                {
                    if (fromAttr)
                    {
                        taint.Add(p.Name);
                    }

                    given[p.Name] = typed;
                }
                else if (p.Default is { } d)
                {
                    Declare(p.Name, d, specified, hidden, caller);
                }
                else
                {
                    hidden.Add(p.Name);
                }
            }

            var argumentTaint = new HashSet<string>(taint, StringComparer.Ordinal);
            Dictionary<string, string> argumentStyles = Resolve(rule, specified, new Inherited(caller, given, hidden), caller, given, limits, attrs, types, argumentTaint);
            foreach ((string name, string value) in given)
            {
                argumentStyles[name] = value;
            }

            // The body: its parameters start from the argument styles, and its own declarations win over them.
            var body = new Dictionary<string, ComponentValueList>(StringComparer.Ordinal);
            var start = new Dictionary<string, string>(argumentStyles, StringComparer.Ordinal);
            var bodyHidden = new HashSet<string>(StringComparer.Ordinal);
            foreach (FunctionParameter p in rule.Parameters)
            {
                if (!start.ContainsKey(p.Name))
                {
                    bodyHidden.Add(p.Name);
                }
            }

            foreach ((string name, ComponentValueList value) in Declarations(rule, attrs))
            {
                CssWideKeyword keyword = CssWideKeywords.Detect(value);
                body.Remove(name);
                start.Remove(name);
                bodyHidden.Remove(name);
                if (keyword != CssWideKeyword.Inherit)
                {
                    argumentTaint.Remove(name);
                }

                // A keyword written as the result is what the call returns, to act where it lands.
                if (name == Result || keyword == CssWideKeyword.None)
                {
                    body[name] = value;
                }
                else if (keyword == CssWideKeyword.Initial && argumentStyles.TryGetValue(name, out string? argument))
                {
                    start[name] = argument;
                    if (taint.Contains(name))
                    {
                        argumentTaint.Add(name);
                    }
                }
                else if (keyword == CssWideKeyword.Inherit && caller.TryGetValue(name, out string? inherited))
                {
                    // The caller's value as it is, its taint with it.
                    start[name] = inherited;
                    if (tainted?.Contains(name) == true)
                    {
                        argumentTaint.Add(name);
                    }
                }
                else
                {
                    bodyHidden.Add(name);
                }
            }

            types[Result] = rule.Returns;
            Dictionary<string, string> styles = Resolve(rule, body, new Inherited(caller, start, bodyHidden), caller, argumentStyles, limits, attrs, types, argumentTaint);
            if (calls.Cyclic.Contains(rule) || !styles.TryGetValue(Result, out string? result))
            {
                return null;
            }

            resultTainted = argumentTaint.Contains(Result);
            return result;
        }
        finally
        {
            calls.Stack.RemoveAt(calls.Stack.Count - 1);
            if (calls.Stack.Count == 0)
            {
                calls.Cyclic.Clear();
            }
        }
    }

    // A CSS-wide keyword in a hypothetical element: inherit (and what behaves as it for an inherited property) takes the caller's value, initial
    // leaves the property guaranteed-invalid.
    private static void Declare(string name, ComponentValueList value, Dictionary<string, ComponentValueList> specified, HashSet<string> hidden, IReadOnlyDictionary<string, string> caller)
    {
        CssWideKeyword keyword = CssWideKeywords.Detect(value);
        if (keyword == CssWideKeyword.None)
        {
            specified[name] = value;
        }
        else if (keyword == CssWideKeyword.Inherit && caller.TryGetValue(name, out string? inherited))
        {
            specified[name] = CssTree.ParseComponentValueList(inherited).Values;
        }
        else
        {
            hidden.Add(name);
        }
    }

    // The declarations of the body that apply, in order: conditional group rules act as if their contents stood in their place.
    private static List<(string Name, ComponentValueList Value)> Declarations(FunctionRule rule, AttrScope attrs)
    {
        var list = new List<(string, ComponentValueList)>();
        var frames = new Stack<CssNodeList.Enumerator>();
        frames.Push(rule.Node.Children.GetEnumerator());
        while (frames.Count > 0)
        {
            CssNodeList.Enumerator children = frames.Pop();
            if (!children.MoveNext())
            {
                continue;
            }

            CssNode child = children.Current;
            frames.Push(children);
            if (child.Kind == CssNodeKind.Declaration)
            {
                bool custom = child.Name.StartsWith("--", StringComparison.Ordinal) && child.Name.Length > 2;
                if ((custom || child.NameEqualsIgnoreCase(Result)) && !child.IsImportant && VarSubstitution.IsValidSyntax(child.Value))
                {
                    list.Add((custom ? child.Name : Result, child.Value));
                }
            }
            else if (child.Kind == CssNodeKind.AtRule && child.HasBlock && Holds(rule, child, attrs))
            {
                frames.Push(child.Children.GetEnumerator());
            }
        }

        return list;
    }

    private static bool Holds(FunctionRule rule, CssNode group, AttrScope attrs)
    {
        // Container queries are answered when the value is made for the element.
        if (group.AtRuleKind == AtRuleKind.Container)
        {
            return rule.Containers is { } containers && containers.TryGetValue(group.PreludeRange.Start, out ContainerCondition? condition) && attrs.ContainersHeld?.Contains(condition) == true;
        }

        if (group.AtRuleKind == AtRuleKind.Media)
        {
            return rule.Sheet.MediaOf(group).Matches(ElementConditions.ReadMedia());
        }

        return group.AtRuleKind == AtRuleKind.Supports && SupportsCondition.Parse(group.Prelude.Trimmed(), ElementConditions.Supports).Evaluate();
    }

    // Resolves the styles of the hypothetical element: a child of the calling one, with the parameters and the result registered with their types.
    private static Dictionary<string, string> Resolve(
        FunctionRule rule, Dictionary<string, ComponentValueList> specified, IReadOnlyDictionary<string, string> inherited, IReadOnlyDictionary<string, string> caller,
        Dictionary<string, string> initial, VarLimits limits, AttrScope attrs, Dictionary<string, RegisteredProperty?> types, HashSet<string> tainted)
    {
        return VarSubstitution.ResolveCustomProperties(
            specified,
            inherited,
            limits,
            (name, text) => Typed(types.GetValueOrDefault(name), text),
            // A typed value is computed inside the function, and its random() is drawn here, keyed by the function: each call is an element of
            // its own to element-scoped. Without a type the random() stays as written and is drawn where the value is used.
            name =>
            {
                AttrScope scope = attrs.ForFunction(rule.ScopeRoot, types);
                scope.Property = types.GetValueOrDefault(name) is not { IsUniversal: false } ? null : rule.Name + " " + name;
                scope.RandomCall = attrs.RandomCall + "/" + attrs.Property + "#" + (attrs.Functions?.Calls ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return scope;
            },
            tainted,
            // A keyword that substitution produced acts on the hypothetical element: initial is what the call was given.
            (name, keyword, text) => name == Result ? text : keyword == CssWideKeyword.Initial ? initial.GetValueOrDefault(name) : keyword == CssWideKeyword.Inherit ? caller.GetValueOrDefault(name) : null);
    }

    // The computed form of a value under a type, or null when it does not match. A length in the units of a font stays as written, so it is
    // worked out where the calling declaration uses it: font-size against the parent's font, everything else against the element's.
    private static string? Typed(RegisteredProperty? type, string text)
    {
        if (type is null || type.IsUniversal)
        {
            return text;
        }

        ElementConditions.Element element = ElementConditions.Current;
        LengthContext lengths = element.Engine?.CustomLengthContext(element.Parent, element.Ids, element.Values) ?? StyleContext.Default.CreateLengthContext();
        string? computed = type.Compute(text, in lengths);
        return computed is null ? null : UsesFontUnits(text) ? text : computed;
    }

    private static bool UsesFontUnits(string text)
    {
        TokenRange r = TokenRange.Of(CssTree.ParseComponentValueList(text).Values);
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) == CssTokenKind.Dimension && r.TryUnit(i, out CssUnit unit)
                && unit is CssUnit.Em or CssUnit.XHeight or CssUnit.Ch or CssUnit.Ic or CssUnit.Cap or CssUnit.Lh)
            {
                return true;
            }
        }

        return false;
    }
}
