using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneEngine;

/// <summary>The fonts' own ratios of the font-relative units, which a layout engine measures.</summary>
public interface IStyleFontMetrics
{
    /// <summary>x-height, cap height, the advance of "0" and of "水" as fractions of the font size.</summary>
    (double Ex, double Cap, double Ch, double Ic) Ratios(TextStyle text);
}

/// <summary>What computed values depend on apart from declarations and the parent.</summary>
public sealed record StyleEnvironment
{
    /// <summary>The viewport sizes and the root's font size and line height, which relative units resolve against.</summary>
    public LengthContext Lengths { get; init; } = LengthContext.Default;

    /// <summary>The value of <c>prefers-color-scheme</c>.</summary>
    public bool PrefersDark { get; init; }

    /// <summary>The host's system colors, or null for the engine's own.</summary>
    public OneRender.SystemColorPalette? SystemColors { get; init; }

    /// <summary>The measured font ratios, or null for the fallbacks of CSS Values 4.</summary>
    public IStyleFontMetrics? FontMetrics { get; init; }
}

/// <summary>
/// Computes one element's style. <see cref="Start"/> takes the parent's inherited groups and the initial values of the
/// others, <see cref="Declare(StyleValue)"/> takes each cascaded winner in any order, and <see cref="Build"/> computes
/// them in the order their dependencies need. A group is copied only when a value in it differs, so reuse one builder.
/// Layout and animation may also write a group directly after <see cref="Build"/> and build again.
/// </summary>
public sealed class StyleBuilder
{
    private readonly List<(StyleProperty Property, object? Specified, CssWideKeyword Keyword)> _declared = [];
    private InheritedStyle _inherited = InheritedStyle.Initial;
    private TextStyle _text = TextStyle.Initial;
    private BoxStyle _box = BoxStyle.Initial;
    private PaintStyle _paint = PaintStyle.Initial;
    private RareStyle _rare = RareStyle.Initial;
    private int _owned; // one bit per StyleGroup: the record is the builder's own copy
    private int _order;

    /// <summary>The parent's style; the initial style for the root.</summary>
    public ComputedStyle Parent { get; private set; } = ComputedStyle.Initial;

    /// <summary>True for the document's root element.</summary>
    public bool IsRoot { get; private set; }

    /// <summary>The environment given to <see cref="Start"/>.</summary>
    public StyleEnvironment Environment { get; private set; } = new();

    /// <summary>The inherited group as it stands. Do not write to it: see <see cref="WriteInherited"/>.</summary>
    public InheritedStyle Inherited => _inherited;

    /// <summary>The text group as it stands.</summary>
    public TextStyle Text => _text;

    /// <summary>The box group as it stands.</summary>
    public BoxStyle Box => _box;

    /// <summary>The paint group as it stands.</summary>
    public PaintStyle Paint => _paint;

    /// <summary>The rare group as it stands.</summary>
    public RareStyle Rare => _rare;

    /// <summary>The inherited group, copied first if it is shared.</summary>
    public InheritedStyle WriteInherited() => Own(StyleGroup.Inherited) ? _inherited = _inherited with { } : _inherited;

    /// <summary>The text group, copied first if it is shared.</summary>
    public TextStyle WriteText() => Own(StyleGroup.Text) ? _text = _text with { } : _text;

    /// <summary>The box group, copied first if it is shared.</summary>
    public BoxStyle WriteBox() => Own(StyleGroup.Box) ? _box = _box with { } : _box;

    /// <summary>The paint group, copied first if it is shared.</summary>
    public PaintStyle WritePaint() => Own(StyleGroup.Paint) ? _paint = _paint with { } : _paint;

    /// <summary>The rare group, copied first if it is shared.</summary>
    public RareStyle WriteRare() => Own(StyleGroup.Rare) ? _rare = _rare with { } : _rare;

    /// <summary>Begins an element.</summary>
    /// <param name="parent">The parent's style; ignored for the root.</param>
    /// <param name="isRoot">True for the document's root element.</param>
    /// <param name="environment">Viewport, root font and preferences.</param>
    public void Start(in ComputedStyle parent, bool isRoot, StyleEnvironment environment)
    {
        Parent = isRoot ? ComputedStyle.Initial : parent;
        IsRoot = isRoot;
        Environment = environment;
        _inherited = Parent.Inherited;
        _text = Parent.Text;
        _box = BoxStyle.Initial;
        _paint = PaintStyle.Initial;
        _rare = RareStyle.Initial;
        _owned = 0;
        _order = 0;
        _declared.Clear();
    }

    /// <summary>
    /// Takes a cascaded value, with <c>var()</c> substituted and shorthands expanded. A property without a typed value
    /// and an invalid value are ignored. The value is parsed once and remembered on <paramref name="value"/>.
    /// </summary>
    public void Declare(StyleValue value)
    {
        if (StyleProperties.Get(value.PropertyId) is not { } property)
        {
            return;
        }

        CssWideKeyword keyword = value.IsInherited ? CssWideKeyword.Inherit : value.IsInitial ? CssWideKeyword.Initial : value.Keyword;
        if (keyword != CssWideKeyword.None)
        {
            _declared.Add((property, null, keyword));
            return;
        }

        object specified = value.TypedValue ??= property.Parse(value.Tokens) ?? StyleValue.InvalidTyped;
        if (specified != StyleValue.InvalidTyped)
        {
            _declared.Add((property, specified, CssWideKeyword.None));
        }
    }

    /// <summary>Takes a value that no cascade holds, such as an animation's.</summary>
    /// <returns>False if the property has no typed value or the value is invalid.</returns>
    public bool Declare(StyleProperty property, ComponentValueList value)
    {
        if (property.Parse(value) is not { } specified)
        {
            return false;
        }

        _declared.Add((property, specified, CssWideKeyword.None));
        return true;
    }

    /// <summary>Computes what was declared and returns the style.</summary>
    public ComputedStyle Build()
    {
        bool sized = false, colored = false;
        for (_order = 0; _order <= StyleOrder.Rest; _order++)
        {
            // A size that is inherited follows the family; the root's initial color follows the color scheme.
            if (_order == StyleOrder.Font && !sized)
            {
                StyleProperties.RebaseInheritedFontSize(this);
            }

            if (_order == StyleOrder.Rest && IsRoot && !colored && _inherited.DarkScheme)
            {
                WriteText().Color = OneRender.Style.SystemColors.CanvasText(true, Environment.SystemColors);
            }

            foreach ((StyleProperty property, object? specified, CssWideKeyword keyword) in _declared)
            {
                if (property.Order != _order)
                {
                    continue;
                }

                sized |= _order == StyleOrder.FontSize && specified is not null;
                colored |= _order == StyleOrder.Color;
                if (specified is not null)
                {
                    property.Apply(this, specified);
                }
                else if (keyword == CssWideKeyword.Inherit || (keyword == CssWideKeyword.Unset && PropertyTable.All[property.Id].Inherited == PropertyInheritance.Yes))
                {
                    property.Copy(this, Parent);
                }
                else
                {
                    property.Copy(this, ComputedStyle.Initial);
                }
            }
        }

        // CSS 2 section 9.7: an absolutely positioned box does not float.
        if (_box.Floating != OneRender.Style.FloatKind.None && _box.Position is OneRender.Style.PositionKind.Absolute or OneRender.Style.PositionKind.Fixed)
        {
            WriteBox().Floating = OneRender.Style.FloatKind.None;
        }

        _declared.Clear();
        _owned = 0; // the records are part of a style now: a further write copies
        return new ComputedStyle(_inherited, _text, _box, _paint, _rare);
    }

    /// <summary>
    /// The context the property being computed resolves lengths in: the parent's font up to <c>font-size</c> itself
    /// (CSS Values 4 §6.1.1), the element's own after it, and its own line height once that is computed.
    /// </summary>
    public LengthContext Lengths
    {
        get
        {
            TextStyle font = _order <= StyleOrder.FontSize ? Parent.Text : _text;
            TextStyle line = _order <= StyleOrder.LineHeight ? Parent.Text : _text;
            LengthContext c = Environment.Lengths with
            {
                FontSize = font.FontSize,
                LineHeight = line.UsedLineHeight,
                VerticalWritingMode = _inherited.WritingMode != OneRender.Style.WritingModeKind.HorizontalTb,
            };
            if (IsRoot && _order > StyleOrder.FontSize)
            {
                c = c with { RootFontSize = _text.FontSize };
            }

            if (Environment.FontMetrics is { } metrics)
            {
                (double ex, double cap, double ch, double ic) = metrics.Ratios(font);
                c = c with { ExRatio = ex, CapRatio = cap, ChRatio = ch, IcRatio = ic };
            }

            return c;
        }
    }

    // True the first time a group is asked for since the builder took it.
    private bool Own(StyleGroup group)
    {
        int bit = 1 << (int)group;
        if ((_owned & bit) != 0)
        {
            return false;
        }

        _owned |= bit;
        return true;
    }
}
