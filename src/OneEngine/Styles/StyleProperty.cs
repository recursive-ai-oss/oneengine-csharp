using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneEngine;

/// <summary>Which of the five records holds a property.</summary>
public enum StyleGroup : byte
{
    /// <summary><see cref="InheritedStyle"/>.</summary>
    Inherited,

    /// <summary><see cref="TextStyle"/>.</summary>
    Text,

    /// <summary><see cref="BoxStyle"/>.</summary>
    Box,

    /// <summary><see cref="PaintStyle"/>.</summary>
    Paint,

    /// <summary><see cref="RareStyle"/>.</summary>
    Rare,
}

// The order in which a builder computes properties: a later one may read the computed value of an earlier one.
internal static class StyleOrder
{
    public const int Scheme = 0; // color-scheme: every color reads the used scheme
    public const int Mode = 1; // zoom, writing-mode, text-orientation: viewport-relative and ch units read them
    public const int FontChoice = 2; // font-family, math-depth: font-size reads them
    public const int FontSize = 3; // em
    public const int Font = 4; // what chooses the face: ex, cap, ch, ic
    public const int LineHeight = 5; // lh
    public const int Color = 6; // currentcolor
    public const int Rest = 7;
}

/// <summary>
/// One longhand with a typed computed value: how it is parsed, computed into a builder, inherited, compared and written.
/// Parsing is apart from computing so that a declaration is parsed once and computed for each element it applies to.
/// </summary>
public abstract class StyleProperty
{
    private protected StyleProperty(string name, StyleGroup group, Dirt dirt, int order)
    {
        Name = name;
        Id = PropertyTable.IdOf(name);
        Group = group;
        Dirt = dirt;
        Order = order;
    }

    /// <summary>The longhand's name.</summary>
    public string Name { get; }

    /// <summary>The id <see cref="PropertyTable.IdOf"/> gives the name.</summary>
    public int Id { get; }

    /// <summary>The record that holds the value.</summary>
    public StyleGroup Group { get; }

    /// <summary>What a change of the value leaves to do.</summary>
    public Dirt Dirt { get; }

    internal int Order { get; }

    /// <summary>The declared value, which depends on no element; null if the value is invalid.</summary>
    public abstract object? Parse(ComponentValueList value);

    /// <summary>Computes a parsed value into the builder.</summary>
    public abstract void Apply(StyleBuilder builder, object specified);

    /// <summary>Gives the builder the value <paramref name="from"/> has (inheritance, <c>initial</c>).</summary>
    public abstract void Copy(StyleBuilder builder, in ComputedStyle from);

    /// <summary>True if both styles have the same value.</summary>
    public abstract bool Same(in ComputedStyle a, in ComputedStyle b);

    /// <summary>The computed value as <c>getComputedStyle</c> writes it.</summary>
    public abstract string Serialize(in ComputedStyle style);
}

/// <summary>Parses a declared value into something that depends on no element; false if the value is invalid.</summary>
internal delegate bool StyleParser<TSpecified>(ComponentValueList value, out TSpecified specified);

// The definition every property is made of. TValue is what the record holds (a tuple for a property with several members).
internal sealed class StyleProperty<TGroup, TSpecified, TValue>(
    GroupAccess<TGroup> group,
    string name,
    Dirt dirt,
    int order,
    Func<TGroup, TValue> get,
    Action<TGroup, TValue> set,
    StyleParser<TSpecified> parse,
    Func<StyleBuilder, TSpecified, TValue> compute,
    Func<TValue, ComputedStyle, string> serialize)
    : StyleProperty(name, group.Group, dirt, order)
    where TGroup : class
{
    public override object? Parse(ComponentValueList value) => parse(value, out TSpecified specified) ? specified : null;

    public override void Apply(StyleBuilder builder, object specified) => Set(builder, compute(builder, (TSpecified)specified));

    public override void Copy(StyleBuilder builder, in ComputedStyle from) => Set(builder, get(group.Of(in from)));

    public override bool Same(in ComputedStyle a, in ComputedStyle b) =>
        EqualityComparer<TValue>.Default.Equals(get(group.Of(in a)), get(group.Of(in b)));

    public override string Serialize(in ComputedStyle style) => serialize(get(group.Of(in style)), style);

    // A record is copied only when a value in it changes, so an unchanged group stays the parent's or the initial one.
    private void Set(StyleBuilder builder, TValue value)
    {
        if (!EqualityComparer<TValue>.Default.Equals(get(group.In(builder)), value))
        {
            set(group.Write(builder), value);
        }
    }
}

// How a definition reaches its record. Define and its short forms are the pattern a property is added with.
internal sealed class GroupAccess<TGroup>(StyleGroup group, Func<ComputedStyle, TGroup> of, Func<StyleBuilder, TGroup> @in, Func<StyleBuilder, TGroup> write)
    where TGroup : class
{
    public StyleGroup Group { get; } = group;

    public TGroup Of(in ComputedStyle style) => of(style);

    public TGroup In(StyleBuilder builder) => @in(builder);

    public TGroup Write(StyleBuilder builder) => write(builder);

    // The general form.
    public StyleProperty Define<TSpecified, TValue>(string name, Dirt dirt, Func<TGroup, TValue> get, Action<TGroup, TValue> set,
        StyleParser<TSpecified> parse, Func<StyleBuilder, TSpecified, TValue> compute, Func<TValue, ComputedStyle, string> serialize, int order = StyleOrder.Rest) =>
        new StyleProperty<TGroup, TSpecified, TValue>(this, name, dirt, order, get, set, parse, compute, serialize);

    // A value that computes to what was specified.
    public StyleProperty Value<TValue>(string name, Dirt dirt, Func<TGroup, TValue> get, Action<TGroup, TValue> set,
        StyleParser<TValue> parse, Func<TValue, string> serialize, int order = StyleOrder.Rest) =>
        Define(name, dirt, get, set, parse, static (_, v) => v, (v, _) => serialize(v), order);

    // One keyword of a list; words[i] is the enum value i.
    public StyleProperty Keyword<TEnum>(string name, Dirt dirt, Func<TGroup, TEnum> get, Action<TGroup, TEnum> set, string[] words, int order = StyleOrder.Rest)
        where TEnum : struct, Enum
    {
        TEnum[] values = Enum.GetValues<TEnum>();
        return Value(name, dirt, get, set,
            (ComponentValueList v, out TEnum k) =>
            {
                int i = StyleParsing.Word(v, words);
                k = i < 0 ? default : values[i];
                return i >= 0;
            },
            k => words[Array.IndexOf(values, k)],
            order);
    }
}

internal static class Groups
{
    public static readonly GroupAccess<InheritedStyle> Inherited = new(StyleGroup.Inherited, static s => s.Inherited, static b => b.Inherited, static b => b.WriteInherited());
    public static readonly GroupAccess<TextStyle> Text = new(StyleGroup.Text, static s => s.Text, static b => b.Text, static b => b.WriteText());
    public static readonly GroupAccess<BoxStyle> Box = new(StyleGroup.Box, static s => s.Box, static b => b.Box, static b => b.WriteBox());
    public static readonly GroupAccess<PaintStyle> Paint = new(StyleGroup.Paint, static s => s.Paint, static b => b.Paint, static b => b.WritePaint());
    public static readonly GroupAccess<RareStyle> Rare = new(StyleGroup.Rare, static s => s.Rare, static b => b.Rare, static b => b.WriteRare());
}

/// <summary>The properties that have typed computed values.</summary>
public static partial class StyleProperties
{
    private static readonly StyleProperty?[] ById = new StyleProperty?[PropertyTable.All.Count];
    private static readonly List<StyleProperty>[] ByGroup = [[], [], [], [], []];

#pragma warning disable CA1810 // The partial methods of each group's file register in a fixed order.
    static StyleProperties()
    {
        var list = new List<StyleProperty>();
        AddInherited(list);
        AddText(list);
        AddBox(list);
        AddPaint(list);
        AddRare(list);
        foreach (StyleProperty p in list)
        {
            ById[p.Id] = p;
            ByGroup[(int)p.Group].Add(p);
        }

        All = list;
    }
#pragma warning restore CA1810

    /// <summary>Every property with a typed value.</summary>
    public static IReadOnlyList<StyleProperty> All { get; }

    /// <summary>The property with this id, or null if it has no typed value.</summary>
    public static StyleProperty? Get(int id) => (uint)id < (uint)ById.Length ? ById[id] : null;

    /// <summary>The property with this name, or null if it has no typed value.</summary>
    public static StyleProperty? Find(string name) => Get(PropertyTable.IdOf(name));

    // One file for each group adds its definitions.
    static partial void AddInherited(List<StyleProperty> to);

    static partial void AddText(List<StyleProperty> to);

    static partial void AddBox(List<StyleProperty> to);

    static partial void AddPaint(List<StyleProperty> to);

    static partial void AddRare(List<StyleProperty> to);

    internal static Dirt Difference(StyleGroup group, in ComputedStyle old, in ComputedStyle now)
    {
        Dirt dirt = Dirt.None;
        bool found = false;
        foreach (StyleProperty p in ByGroup[(int)group])
        {
            if (!p.Same(in old, in now))
            {
                dirt |= p.Dirt;
                found = true;
            }
        }

        // The records are not the same object, so a member no property owns may differ: assume it moves things.
        return found ? dirt : Dirt.Layout | Dirt.Paint;
    }
}
