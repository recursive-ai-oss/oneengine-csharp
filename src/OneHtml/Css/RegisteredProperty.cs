using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A registered custom property (CSS Properties and Values API 1, section 2): a custom property with a value syntax, an inheritance flag
/// and an initial value. Registration comes from <see cref="StyleContext.RegisteredProperties"/> (<c>CSS.registerProperty</c>) or from
/// an <c>@property</c> rule. A registered property's computed value is typed by its syntax (a length is absolute, in px; an angle is in deg; a
/// color is an sRGB color), it is inherited only when <see cref="Inherits"/> says so, and a value that does not match the syntax is invalid at
/// computed-value time, so the property takes its initial value (or the inherited one for an inheriting property, as <c>unset</c> does).
/// </summary>
public sealed class RegisteredProperty
{
    private const int MaxSyntaxLength = 1024;

    private readonly Alternative[]? _alternatives; // null for the universal syntax
    private bool _viewportInitial; // the initial value uses viewport units, so its computed form depends on the viewport

    private RegisteredProperty(string name, string syntax, bool inherits, string? initialValue, Alternative[]? alternatives, string? initialComputed)
    {
        Name = name;
        Syntax = syntax;
        Inherits = inherits;
        InitialValue = initialValue;
        _alternatives = alternatives;
        InitialComputed = initialComputed;
    }

    /// <summary>The property name, <c>--</c> followed by at least one character, as written (custom property names are case-sensitive).</summary>
    public string Name { get; }

    /// <summary>The syntax string as given: <c>*</c>, or <c>|</c>-separated component names (<c>&lt;length&gt;</c>), keywords, with <c>+</c> or <c>#</c> after a component name for a list.</summary>
    public string Syntax { get; }

    /// <summary>Whether children inherit the computed value.</summary>
    public bool Inherits { get; }

    /// <summary>The initial value as given, or null when there is none (allowed only for the universal syntax).</summary>
    public string? InitialValue { get; }

    /// <summary>True for the universal syntax <c>*</c>.</summary>
    public bool IsUniversal => _alternatives is null;

    // The initial value in its computed form; null for none.
    internal string? InitialComputed { get; }

    // The initial value in its computed form for a context (the viewport can matter); null for none.
    internal string? InitialFor(in LengthContext context) =>
        _viewportInitial && InitialValue is not null ? ComputeCore(InitialValue, in context, independentOnly: true) : InitialComputed;

    /// <summary>Validates and creates a registration.</summary>
    /// <param name="name">A name starting with <c>--</c>.</param>
    /// <param name="syntax">The syntax string.</param>
    /// <param name="inherits">Whether the property inherits.</param>
    /// <param name="initialValue">The initial value text; required unless the syntax is <c>*</c>, and then it must be computationally independent: no <c>var()</c>, no font-relative or container units (<c>em</c>, <c>cqw</c>, ...). <c>currentcolor</c>, also inside a color function, and viewport units are allowed.</param>
    /// <exception cref="ArgumentException">The name, syntax or initial value is invalid.</exception>
    /// <exception cref="ArgumentNullException">The name or syntax is null.</exception>
    public static RegisteredProperty Create(string name, string syntax, bool inherits, string? initialValue)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(syntax);
        return TryCreate(name, syntax, inherits, initialValue, out RegisteredProperty? p, out string? error)
            ? p!
            : throw new ArgumentException(error, nameof(syntax));
    }

    /// <summary>Validates and creates a registration without throwing.</summary>
    /// <param name="name">A name starting with <c>--</c>.</param>
    /// <param name="syntax">The syntax string.</param>
    /// <param name="inherits">Whether the property inherits.</param>
    /// <param name="initialValue">The initial value text; see <see cref="Create"/>.</param>
    /// <param name="property">The registration.</param>
    /// <param name="error">What is wrong, when false.</param>
    public static bool TryCreate(string name, string syntax, bool inherits, string? initialValue, out RegisteredProperty? property, out string? error)
    {
        property = null;
        error = null;
        if (name is null || !name.StartsWith("--", StringComparison.Ordinal) || name.Length < 3)
        {
            error = "The name must start with \"--\" and have a character after it.";
            return false;
        }

        if (syntax is null || syntax.Length > MaxSyntaxLength)
        {
            error = "The syntax is missing or too long.";
            return false;
        }

        string trimmed = syntax.Trim(' ', '\t', '\n', '\r', '\f');
        if (trimmed == "*")
        {
            property = new RegisteredProperty(name, syntax, inherits, initialValue, null, null);
            if (initialValue is not null && !IsValidUniversalInitial(initialValue))
            {
                property = null;
                error = "The initial value is not a valid value.";
                return false;
            }

            property = new RegisteredProperty(name, syntax, inherits, initialValue, null, initialValue?.Trim());
            return true;
        }

        if (!TryParseSyntax(trimmed, out Alternative[]? alts))
        {
            error = "The syntax string is not a valid syntax definition.";
            return false;
        }

        if (initialValue is null)
        {
            error = "A registration whose syntax is not \"*\" needs an initial value.";
            return false;
        }

        var shell = new RegisteredProperty(name, syntax, inherits, initialValue, alts, null);
        LengthContext absolute = LengthContext.Default;
        string? computed = shell.ComputeCore(initialValue, in absolute, independentOnly: true);
        if (computed is null)
        {
            error = "The initial value does not match the syntax or is not computationally independent.";
            return false;
        }

        // Viewport units make the computed initial value depend on the viewport of the context it is read in.
        LengthContext larger = absolute with { ViewportWidth = absolute.ViewportWidth * 2 + 1, ViewportHeight = absolute.ViewportHeight * 2 + 1 };
        var made = new RegisteredProperty(name, syntax, inherits, initialValue, alts, computed);
        made._viewportInitial = !string.Equals(shell.ComputeCore(initialValue, in larger, independentOnly: true), computed, StringComparison.Ordinal);
        property = made;
        return true;
    }

    // The type of a parameter or a result of a custom function: a syntax without a registration's initial value.
    internal static bool TryCreateType(string syntax, out RegisteredProperty? type)
    {
        type = null;
        if (syntax.Length > MaxSyntaxLength)
        {
            return false;
        }

        string trimmed = syntax.Trim(' ', '\t', '\n', '\r', '\f');
        Alternative[]? alternatives = null;
        if (trimmed != "*" && !TryParseSyntax(trimmed, out alternatives))
        {
            return false;
        }

        type = new RegisteredProperty("--type", syntax, true, null, alternatives, null);
        return true;
    }

    // The initial value of a universal registration: any valid value that does not depend on anything else (PVAPI section 2.3): no var(), no
    // CSS-wide keyword, no unmatched closing bracket.
    private static bool IsValidUniversalInitial(string text)
    {
        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(text);
        }
        catch (CssLimitExceededException)
        {
            return false;
        }

        TokenRange r = TokenRange.Of(tree.Values).Trim();
        if (VarSubstitution.ContainsVar(tree.Values) || (!r.IsEmpty && r.Next(r.From) == r.To && r.Kind(r.From) == CssTokenKind.Ident && CssWideKeywords.FromName(r.Name(r.From, out _)) != CssWideKeyword.None))
        {
            return false;
        }

        // A closing bracket must close the innermost open one; blocks left open at the end are closed by the end of the value.
        var open = new Stack<CssTokenKind>();
        for (int i = r.From; i < r.To; i++)
        {
            switch (r.Kind(i))
            {
                case CssTokenKind.Function or CssTokenKind.LeftParen:
                    open.Push(CssTokenKind.RightParen);
                    break;
                case CssTokenKind.LeftBracket:
                    open.Push(CssTokenKind.RightBracket);
                    break;
                case CssTokenKind.LeftBrace:
                    open.Push(CssTokenKind.RightBrace);
                    break;
                case CssTokenKind.RightParen or CssTokenKind.RightBracket or CssTokenKind.RightBrace:
                    if (open.Count == 0 || open.Pop() != r.Kind(i))
                    {
                        return false;
                    }

                    break;
                case CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.Semicolon:
                    return false;
                case CssTokenKind.Delim when open.Count == 0 && r.IsDelim(i, '!'):
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The computed value of a specified value (already substituted of <c>var()</c>) under <paramref name="context"/>, or null when it does not
    /// match the syntax. For the universal syntax the text is returned as it is.
    /// </summary>
    internal string? Compute(string text, in LengthContext context) => _alternatives is null ? text : ComputeCore(text, in context, independentOnly: false);

    /// <summary>Whether a string is a syntax <c>attr()</c>'s <c>type()</c> accepts: <c>*</c> or a syntax definition with no <c>&lt;url&gt;</c> in it.</summary>
    internal static bool IsAttrSyntax(string syntax)
    {
        string trimmed = syntax.Trim(' ', '\t', '\n', '\r', '\f');
        if (trimmed == "*")
        {
            return true;
        }

        if (trimmed.Length > MaxSyntaxLength || !TryParseSyntax(trimmed, out Alternative[]? alts))
        {
            return false;
        }

        foreach (Alternative a in alts!)
        {
            if (a.Type == "url")
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether a text matches a syntax string as <c>attr()</c>'s <c>type()</c> reads it (CSS Values 5 section 8.7): <c>*</c> takes anything, and
    /// <c>&lt;url&gt;</c> is not a component, since an attribute value may not become a URL. A syntax that does not parse matches nothing. Lengths are
    /// checked against a default context only; the value substitutes as written.
    /// </summary>
    internal static bool MatchesSyntax(string syntax, string text)
    {
        string trimmed = syntax.Trim(' ', '\t', '\n', '\r', '\f');
        if (trimmed == "*")
        {
            return true;
        }

        if (trimmed.Length > MaxSyntaxLength || !TryParseSyntax(trimmed, out Alternative[]? alts))
        {
            return false;
        }

        foreach (Alternative a in alts!)
        {
            if (a.Type == "url")
            {
                return false;
            }
        }

        var shell = new RegisteredProperty("--attr", syntax, false, null, alts, null);
        return shell.ComputeCore(text, LengthContext.Default, independentOnly: false) is not null;
    }

    // ---- syntax ----

    private enum Mult : byte
    {
        One,
        Space,
        Comma,
    }

    private readonly record struct Alternative(string Type, Mult Multiplier);

    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "length", "number", "percentage", "length-percentage", "color", "image", "url", "integer", "angle", "time", "resolution", "string",
        "transform-function", "transform-list", "custom-ident",
    };

    private static bool TryParseSyntax(string text, out Alternative[]? alts)
    {
        alts = null;
        var list = new List<Alternative>();
        foreach (string raw in text.Split('|'))
        {
            string part = raw.Trim(' ', '\t', '\n', '\r', '\f');
            if (part.Length == 0)
            {
                return false;
            }

            if (part[0] == '<')
            {
                int close = part.IndexOf('>', StringComparison.Ordinal);
                if (close < 0)
                {
                    return false;
                }

                string type = part[1..close];
                string rest = part[(close + 1)..];
                Mult m = rest switch { "" => Mult.One, "+" => Mult.Space, "#" => Mult.Comma, _ => (Mult)255 };
                if ((byte)m == 255 || !Types.Contains(type) || (type == "transform-list" && m != Mult.One))
                {
                    return false;
                }

                list.Add(type == "transform-list" ? new Alternative("transform-function", Mult.Space) : new Alternative(type, m));
                continue;
            }

            if (!TryKeyword(part, out string? keyword, out Mult km))
            {
                return false;
            }

            list.Add(new Alternative("'" + keyword, km));
        }

        alts = [.. list];
        return true;
    }

    // A keyword alternative: one identifier (escapes decoded), optionally followed by + or #. Not a CSS-wide keyword or `default`.
    private static bool TryKeyword(string part, out string? keyword, out Mult mult)
    {
        keyword = null;
        mult = Mult.One;
        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(part);
        }
        catch (CssLimitExceededException)
        {
            return false;
        }

        TokenRange r = TokenRange.Of(tree.Values);
        int i = r.From;
        if (i >= r.To || r.Kind(i) != CssTokenKind.Ident)
        {
            return false;
        }

        string name = r.IdentString(i);
        i++;
        if (i < r.To && r.Kind(i) == CssTokenKind.Delim && (r.IsDelim(i, '+') || r.IsDelim(i, '#')))
        {
            mult = r.IsDelim(i, '+') ? Mult.Space : Mult.Comma;
            i++;
        }

        if (i != r.To || CssWideKeywords.FromName(name) != CssWideKeyword.None || name.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        keyword = name;
        return true;
    }

    // ---- computing ----

    /// <summary>
    /// The computed form of a typed value under this syntax, as <see cref="Compute"/> gives for the text the value stands for, without the text: the first
    /// alternative that accepts it decides (Properties and Values API 1 section 2.3), a length computes to px and the others keep their kind. Returns
    /// false for the universal syntax and for a value no alternative accepts (invalid at computed-value time).
    /// </summary>
    internal bool TryComputeTyped(in TypedCustomValue value, in LengthContext context, out TypedCustomValue computed)
    {
        computed = default;
        if (_alternatives is null)
        {
            return false;
        }

        foreach (Alternative alt in _alternatives)
        {
            string type = alt.Type;
            if (type[0] == '\'')
            {
                continue;
            }

            // A list syntax (<length>+, <length>#) accepts a single component too, and computes it as the plain syntax does.
            switch (value.Kind)
            {
                case TypedCustomValueKind.Length:
                    if (type is "length" or "length-percentage")
                    {
                        double px = context.ToPx(value.Number, value.Unit);
                        if (!double.IsFinite(px))
                        {
                            return false;
                        }

                        computed = TypedCustomValue.FromLength(px, CssUnit.Px);
                        return true;
                    }

                    break;
                case TypedCustomValueKind.Number:
                    if (type is "number" || (type == "integer" && value.Number == Math.Floor(value.Number)))
                    {
                        computed = value;
                        return true;
                    }

                    // The text 0 is a length too (CSS Values 4 section 6.1: a zero length may drop its unit).
                    if (value.Number == 0 && type is "length" or "length-percentage")
                    {
                        computed = TypedCustomValue.FromLength(0, CssUnit.Px);
                        return true;
                    }

                    break;
                case TypedCustomValueKind.Percentage:
                    if (type is "percentage" or "length-percentage")
                    {
                        computed = value;
                        return true;
                    }

                    break;
                default:
                    if (type == "color")
                    {
                        computed = TypedCustomValue.FromColor(ComputedStyle.Concrete(value.Color));
                        return true;
                    }

                    break;
            }
        }

        return false;
    }

    private string? ComputeCore(string text, in LengthContext ctx, bool independentOnly)
    {
        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(text);
        }
        catch (CssLimitExceededException)
        {
            return null;
        }

        TokenRange r = TokenRange.Of(tree.Values).Trim();
        if (r.IsEmpty)
        {
            return null;
        }

        // The components, with commas as components of their own.
        var comps = new List<int>();
        int i = r.From;
        while (i < r.To)
        {
            comps.Add(i);
            i = r.SkipWs(r.Next(i));
        }

        foreach (Alternative alt in _alternatives!)
        {
            string? result = TryAlternative(alt, r, comps, in ctx, independentOnly);
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }

    private static string? TryAlternative(Alternative alt, TokenRange r, List<int> comps, in LengthContext ctx, bool independentOnly)
    {
        switch (alt.Multiplier)
        {
            case Mult.One:
                return comps.Count == 1 ? Leaf(alt.Type, r, comps[0], in ctx, independentOnly) : null;
            case Mult.Space:
            {
                var sb = new StringBuilder();
                foreach (int c in comps)
                {
                    if (r.Kind(c) == CssTokenKind.Comma || Leaf(alt.Type, r, c, in ctx, independentOnly) is not { } s)
                    {
                        return null;
                    }

                    sb.Append(sb.Length == 0 ? "" : " ").Append(s);
                }

                return sb.Length == 0 ? null : sb.ToString();
            }

            default:
            {
                var sb = new StringBuilder();
                bool expectItem = true;
                foreach (int c in comps)
                {
                    if (expectItem)
                    {
                        if (Leaf(alt.Type, r, c, in ctx, independentOnly) is not { } s)
                        {
                            return null;
                        }

                        sb.Append(sb.Length == 0 ? "" : ", ").Append(s);
                        expectItem = false;
                    }
                    else
                    {
                        if (r.Kind(c) != CssTokenKind.Comma)
                        {
                            return null;
                        }

                        expectItem = true;
                    }
                }

                return expectItem ? null : sb.ToString();
            }
        }
    }

    // Computationally independent (PVAPI section 2.3): no font-relative or container units. Viewport units are allowed, since the viewport is
    // part of the context the computed value is made for.
    private static bool Independent(CssQuantity q)
    {
        if (q.Calc is null)
        {
            return !IsContextLength(q.Unit);
        }

        foreach (CalcNode n in q.Calc.Nodes)
        {
            if (n.Op == CalcOp.Const && IsContextLength(n.Unit))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsContextLength(CssUnit u) =>
        CssUnits.GetDimension(u) == CssDimension.Length && u != CssUnit.Px && !CssUnits.IsAbsoluteLength(u) && !CssUnits.IsViewportRelative(u);

    private static readonly ColorParseOptions DarkColors = new() { DarkScheme = true };

    private static string? Leaf(string type, TokenRange r, int i, in LengthContext ctx, bool independentOnly)
    {
        if (type[0] == '\'')
        {
            return r.Kind(i) == CssTokenKind.Ident && r.IdentString(i).Equals(type[1..], StringComparison.Ordinal) ? type[1..] : null;
        }

        CssQuantity q;
        switch (type)
        {
            case "length":
                if (!CssQuantity.TryParse(r, i, QuantityKinds.Length | QuantityKinds.UnitlessZeroLength, null, out q, out _) || (independentOnly && !Independent(q)))
                {
                    return null;
                }

                return CssUnits.FormatNumber(q.Resolve(in ctx)) + "px";
            case "length-percentage":
                if (!CssQuantity.TryParse(r, i, QuantityKinds.LengthPercentage | QuantityKinds.UnitlessZeroLength, null, out q, out _))
                {
                    return null;
                }

                if (independentOnly && !Independent(q))
                {
                    return null;
                }

                if (!q.IsPercentage)
                {
                    return CssUnits.FormatNumber(q.Resolve(in ctx)) + "px";
                }

                // A calculation with a percentage stays one, with its lengths absolute (Properties and Values API 1 section 2.4).
                return q.Calc is null ? CssUnits.FormatNumber(q.Value) + "%" : SpecifiedValueText.TryMath(r, i, out string? mixed, ctx) ? mixed : q.ToCss();
            case "percentage":
                return CssQuantity.TryParse(r, i, QuantityKinds.Percentage, null, out q, out _) && q.Calc is null ? CssUnits.FormatNumber(q.Value) + "%" : null;
            case "number":
                return CssQuantity.TryParse(r, i, QuantityKinds.Number, null, out q, out _) ? CssUnits.FormatNumber(q.Resolve(in ctx, 1)) : null;
            case "integer":
                // CSS Values 4 section 10.12: a math function where an integer is wanted rounds to the nearest, halves upward.
                return CssQuantity.TryParse(r, i, QuantityKinds.Number | QuantityKinds.IntegerOnly, null, out q, out _) ? CssUnits.FormatNumber(Math.Floor(q.Resolve(in ctx, 1) + 0.5)) : null;
            case "angle":
                return CssQuantity.TryParse(r, i, QuantityKinds.Angle, null, out q, out _) ? CssUnits.FormatNumber(q.Resolve(in ctx)) + "deg" : null;
            case "time":
                return CssQuantity.TryParse(r, i, QuantityKinds.Time, null, out q, out _) ? CssUnits.FormatNumber(q.Resolve(in ctx)) + "s" : null;
            case "resolution":
                return CssQuantity.TryParse(r, i, QuantityKinds.Resolution | QuantityKinds.NonNegative, null, out q, out _) ? CssUnits.FormatNumber(q.Resolve(in ctx)) + "dppx" : null;
            case "color":
            {
                if (!CssColorParser.TryParseAt(r, i, ctx.DarkScheme ? DarkColors : ColorParseOptions.Default, 0, out CssColor c, out int next) || next != r.Next(i))
                {
                    return null;
                }

                // currentcolor, alone or inside a color function, computes to itself, so it is computationally independent too.
                if (c.DependsOnCurrentColor)
                {
                    return c.ToCss();
                }

                return ComputedStyle.Concrete(c).ToCss();
            }

            case "url":
                return r.Kind(i) == CssTokenKind.Url || r.IsFunction(i, "url") ? Raw(r, i) : null;
            case "string":
                return r.Kind(i) == CssTokenKind.QuotedString ? Raw(r, i) : null;
            case "image":
                return IsImage(r, i) ? Raw(r, i) : null;
            case "custom-ident":
                return r.Kind(i) == CssTokenKind.Ident && CssWideKeywords.FromName(r.Name(i, out _)) == CssWideKeyword.None && !r.IsIdent(i, "default") ? Raw(r, i) : null;
            case "transform-function":
                return r.Kind(i) == CssTokenKind.Function && ValueGrammar.ValidateNamed("transform-function", r.Sub(i, r.Next(i))) ? TransformFunction(r, i, in ctx, independentOnly) : null;
            default:
                return null;
        }
    }

    // The computed form of a transform function: its lengths absolute and its math functions worked out (Properties and Values API 1
    // section 2.4). The text stays as written where neither applies.
    private static string? TransformFunction(TokenRange r, int i, in LengthContext ctx, bool independentOnly)
    {
        TokenRange inner = r.Inner(i);
        var sb = new StringBuilder();
        bool changed = false;
        for (int a = inner.SkipWs(inner.From); a < inner.To; a = inner.SkipWs(inner.Next(a)))
        {
            if (inner.Kind(a) == CssTokenKind.Comma)
            {
                sb.Append(", ");
                continue;
            }

            string? computed = null;
            if (inner.Kind(a) == CssTokenKind.Function)
            {
                computed = TransformMath(inner, a, in ctx, independentOnly);
                if (computed is null)
                {
                    return null;
                }
            }
            else if (inner.Kind(a) == CssTokenKind.Dimension && CssQuantity.TryParse(inner, a, QuantityKinds.Length, null, out CssQuantity q, out _))
            {
                if (independentOnly && !Independent(q))
                {
                    return null;
                }

                computed = Supported(q.Resolve(in ctx)) + "px";
            }

            if (sb.Length > 0 && sb[^1] != ' ')
            {
                sb.Append(' ');
            }

            string written = Raw(inner, a);
            changed |= computed is not null && computed != written;
            sb.Append(computed ?? written);
        }

        if (!changed)
        {
            return Raw(r, i);
        }

        string whole = Raw(r, i);
        return whole[..(whole.IndexOf('(', StringComparison.Ordinal) + 1)] + sb + ")";
    }

    // A math function among a transform function's arguments, worked out.
    private static string? TransformMath(TokenRange r, int i, in LengthContext ctx, bool independentOnly)
    {
        if (CssQuantity.TryParse(r, i, QuantityKinds.Number, null, out CssQuantity q, out _))
        {
            return Supported(q.Resolve(in ctx, 1));
        }

        if (CssQuantity.TryParse(r, i, QuantityKinds.Angle, null, out q, out _))
        {
            return Supported(q.Resolve(in ctx)) + "deg";
        }

        if (!CssQuantity.TryParse(r, i, QuantityKinds.LengthPercentage, null, out q, out _) || (independentOnly && !Independent(q)))
        {
            return null;
        }

        if (!q.IsPercentage)
        {
            return Supported(q.Resolve(in ctx)) + "px";
        }

        // A sum with a percentage stays a calculation, where an infinity is written as CSS writes it.
        return q.Calc is null ? Supported(q.Value) + "%" : SpecifiedValueText.TryMath(r, i, out string? mixed, ctx) ? mixed : q.ToCss();
    }

    // CSS Values 4 section 10.9: a top-level calculation's NaN is zero, and a value beyond the supported range is clamped to it.
    private static string Supported(double v)
    {
        const double Largest = 33554400;
        return CssUnits.FormatNumber(double.IsNaN(v) ? 0 : Math.Clamp(v, -Largest, Largest));
    }

    // An <image> is not the keyword none; light-dark() of two images (or none) is an image too.
    private static bool IsImage(TokenRange r, int i)
    {
        if (r.Kind(i) == CssTokenKind.Ident)
        {
            return false;
        }

        if (r.IsFunction(i, "light-dark"))
        {
            TokenRange inner = r.Inner(i);
            int a = inner.SkipWs(inner.From);
            int afterA = a < inner.To ? inner.SkipWs(inner.Next(a)) : inner.To;
            if (a >= inner.To || afterA >= inner.To || inner.Kind(afterA) != CssTokenKind.Comma)
            {
                return false;
            }

            int b = inner.SkipWs(afterA + 1);
            return b < inner.To && inner.SkipWs(inner.Next(b)) >= inner.To && IsImageOrNone(inner, a) && IsImageOrNone(inner, b);
        }

        return ValueKinds.Image(r, i) > 0;
    }

    private static bool IsImageOrNone(TokenRange r, int i) => r.IsIdent(i, "none") || IsImage(r, i);

    private static string Raw(TokenRange r, int i) => r.Sub(i, r.Next(i)).RawText();

    // Whether a computed value of this syntax can be an address.
    internal bool MayHoldUrls => !IsUniversal && (Syntax.Contains("<url>", StringComparison.Ordinal) || Syntax.Contains("<image>", StringComparison.Ordinal));

    // The computed value with its relative url()s made absolute against the sheet that declared it (Properties and Values API 1,
    // "URL resolution"), so that it means the same wherever var() takes it. A same-document #fragment, and an address that has a scheme
    // or does not resolve, stay as written.
    internal static string AbsoluteUrls(string computed, string sheetUrl)
    {
        if (!Uri.TryCreate(sheetUrl, UriKind.Absolute, out Uri? sheet))
        {
            return computed;
        }

        TokenRange r = TokenRange.Parse(computed);
        StringBuilder? sb = null;
        int copied = 0;
        for (int i = r.From; i < r.To; i++)
        {
            // url(a) is one token; url("a") is a function whose first argument is the string.
            int at = i;
            if (r.IsFunction(i, "url"))
            {
                at = r.SkipWs(i + 1);
                if (at >= r.To || r.Kind(at) != CssTokenKind.QuotedString)
                {
                    continue;
                }
            }
            else if (r.Kind(i) != CssTokenKind.Url)
            {
                continue;
            }

            string url = r.StringValue(at);
            if (url.Length == 0 || url[0] == '#' || Uri.TryCreate(url, UriKind.Absolute, out Uri? already) && !already.IsFile
                || !Uri.TryCreate(sheet, url, out Uri? full)
                || OneRender.ResourceAddress.IsDangling(url, sheetUrl))
            {
                continue;
            }

            string quoted = CssSerializer.SerializeString(full.AbsoluteUri);
            ReadOnlySpan<char> written = r.Text(at);
            int start = r.Tree.Tokens[at].Start;
            sb ??= new StringBuilder();
            sb.Append(computed, copied, start - copied).Append(r.Kind(at) == CssTokenKind.Url ? "url(" + quoted + ")" : quoted);
            copied = start + written.Length;
        }

        return sb is null ? computed : sb.Append(computed, copied, computed.Length - copied).ToString();
    }
}
