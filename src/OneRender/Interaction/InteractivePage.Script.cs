using System.Globalization;
using OneRender.Animation;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

/// <summary>The pseudo-element of an element that <c>getComputedStyle(element, pseudo)</c> asks about.</summary>
public enum PseudoElementTarget : byte
{
    /// <summary>The element itself.</summary>
    None,

    /// <summary><c>::before</c>.</summary>
    Before,

    /// <summary><c>::after</c>.</summary>
    After,

    /// <summary><c>::placeholder</c> of an <c>input</c> or <c>textarea</c>: the cascaded style of the placeholder text (CSS Pseudo-Elements 4 §3, HTML rendering §15.5.4).</summary>
    Placeholder,

    /// <summary><c>::selection</c>: the cascaded highlight style (CSS Pseudo-Elements 4 §3).</summary>
    Selection,

    /// <summary><c>::marker</c>: the cascaded style of the list marker.</summary>
    Marker,

    /// <summary><c>::picker(select)</c>: the picker of a <c>select</c> with its base appearance (CSS Forms 1, the <c>::picker()</c> pseudo-element). Its box exists while the picker shows.</summary>
    Picker,

    /// <summary><c>::picker-icon</c>: the icon of a <c>select</c> with its base appearance (CSS Forms 1, the <c>::picker-icon</c> pseudo-element).</summary>
    PickerIcon,

    /// <summary><c>::checkmark</c>: the mark of a selected <c>option</c> in a <c>select</c> with its base appearance (CSS Forms 1; CSS Pseudo-Elements 4 lists it among the tree-abiding pseudo-elements). Its box exists while the option's does.</summary>
    Checkmark,

    /// <summary><c>::backdrop</c>: the box painted under an element in the top layer (CSS Position 4). Its box exists while the element is in the top layer.</summary>
    Backdrop,

    /// <summary>
    /// <c>::first-letter</c> of a block container (CSS Pseudo-Elements 4 §2.2), for resolved values only: it cannot be animated from script,
    /// hit testing does not name it and <c>LayoutQueries.TryGetPseudoElementRect</c> does not answer for it.
    /// </summary>
    FirstLetter,

    /// <summary><c>::scroll-marker</c> (CSS Overflow 5), as what <see cref="InteractivePage.TryGetEventPseudoElement"/> names a pointer or click event on; no other method takes it.</summary>
    ScrollMarker,
}

/// <summary>The viewport a page is laid out in: what <c>innerWidth</c>, <c>innerHeight</c> and <c>devicePixelRatio</c> report.</summary>
public readonly struct ViewportInfo : IEquatable<ViewportInfo>
{
    /// <summary>Creates a viewport description.</summary>
    /// <param name="width">Width in CSS px.</param>
    /// <param name="height">Height in CSS px.</param>
    /// <param name="devicePixelRatio">Device pixels per CSS px.</param>
    public ViewportInfo(double width, double height, double devicePixelRatio)
    {
        Width = width;
        Height = height;
        DevicePixelRatio = devicePixelRatio;
    }

    /// <summary>The layout viewport width in CSS px.</summary>
    public double Width { get; }

    /// <summary>The layout viewport height in CSS px.</summary>
    public double Height { get; }

    /// <summary>Device pixels per CSS px.</summary>
    public double DevicePixelRatio { get; }

    /// <inheritdoc />
    public bool Equals(ViewportInfo other) => Width.Equals(other.Width) && Height.Equals(other.Height) && DevicePixelRatio.Equals(other.DevicePixelRatio);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ViewportInfo v && Equals(v);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Width, Height, DevicePixelRatio);

    /// <summary>Equality.</summary>
    public static bool operator ==(ViewportInfo left, ViewportInfo right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(ViewportInfo left, ViewportInfo right) => !left.Equals(right);
}

/// <summary>Receives a change of the viewport size or the device pixel ratio, after the page has been laid out for the new one.</summary>
/// <param name="page">The page.</param>
/// <param name="previous">The viewport before the change.</param>
/// <param name="current">The viewport now.</param>
public delegate void ViewportChangedHandler(InteractivePage page, in ViewportInfo previous, in ViewportInfo current);

public sealed partial class InteractivePage
{
    private MediaFeatures? _mediaCache;
    private MediaFeatures? _mediaCacheBase;

    /// <summary>The viewport size and device pixel ratio the page is laid out for.</summary>
    public ViewportInfo Viewport => new(_options.ViewportWidth, _options.ViewportHeight, _options.DevicePixelRatio);

    /// <summary>
    /// Raised by <see cref="Resize"/>, <see cref="SetDevicePixelRatio"/> and <see cref="SetViewport"/> when the viewport size or the ratio actually changed,
    /// after styles and layout follow the new values and before the call returns. A script runtime re-evaluates its <c>matchMedia</c> lists
    /// against <see cref="MediaEnvironment"/> then and queues the <c>change</c> events. Not raised for a call that changes nothing.
    /// </summary>
    public event ViewportChangedHandler? ViewportChanged;

    /// <summary>
    /// The media features the page is evaluated against, with the current viewport size and ratio: pass it to OneHtml's
    /// <c>MediaQueryList.Matches</c> to answer <c>matchMedia()</c>. The same object is returned until the viewport or the style context changes.
    /// </summary>
    public MediaFeatures MediaEnvironment
    {
        get
        {
            MediaFeatures baseFeatures = CurrentMedia;
            MediaFeatures? cached = _mediaCache;
            if (cached is null || !ReferenceEquals(_mediaCacheBase, baseFeatures) || cached.Width != _options.ViewportWidth || cached.Height != _options.ViewportHeight || cached.DevicePixelRatio != _options.DevicePixelRatio)
            {
                cached = baseFeatures with { Width = _options.ViewportWidth, Height = _options.ViewportHeight, DevicePixelRatio = _options.DevicePixelRatio };
                _mediaCache = cached;
                _mediaCacheBase = baseFeatures;
            }

            return cached;
        }
    }

    private void RaiseViewportChanged(in ViewportInfo previous) => ViewportChanged?.Invoke(this, in previous, Viewport);

    // ------------------------------------------------------------------ resolved values

    /// <summary>
    /// The resolved value of a property of an element or one of its pseudo-elements (CSSOM §9, what <c>getComputedStyle().getPropertyValue()</c> returns):
    /// the used value from layout for the properties that have one (see <see cref="LayoutQueries.GetResolvedValue(StyledNode, string)"/>), otherwise the
    /// computed value from OneHtml's cascade, including custom properties, properties the engine does not compute and elements with
    /// <c>display: none</c>, which have no box.
    /// </summary>
    /// <param name="element">An element of the page.</param>
    /// <param name="property">A property name, ASCII case-insensitive (custom properties are case-sensitive).</param>
    /// <param name="pseudo">The generated box or highlight to ask about; default the element itself. Placeholder, selection and marker answer with the cascaded computed value.</param>
    /// <returns>The value; the empty string for an unknown property (as CSSOM does), and null for a node that is not an element of this page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="property"/> is null.</exception>
    public string? GetResolvedValue(Node element, string property, PseudoElementTarget pseudo = PseudoElementTarget.None)
    {
        ArgumentNullException.ThrowIfNull(property);
        FlushPending();
        if (element.IsNull || !ReferenceEquals(element.Document, _page.Document) || element.Kind != NodeKind.Element)
        {
            return null;
        }

        StyledNode s = _page.Styled.FindBySource(element.Index);
        // A marker or backdrop answers with its cascaded value unless something animates its box.
        bool boxed = AnimationKeys.HasBox(pseudo);
        if (pseudo == PseudoElementTarget.FirstLetter)
        {
            s = FirstLetterBox(element, s);
            boxed = !s.IsNull;
        }
        else if (!s.IsNull && boxed)
        {
            s = _page.Styled.FindPseudoBox(s, pseudo);
            if (pseudo is PseudoElementTarget.Marker or PseudoElementTarget.Backdrop && (s.IsNull || _page.Motion?.Animates(_page.Styled, s.Index) != true))
            {
                (s, boxed) = (default, false);
            }
        }

        if (!s.IsNull && (pseudo == PseudoElementTarget.None || boxed) && property.StartsWith("--", StringComparison.Ordinal)
            && _page.Motion is { } motion && motion.TryGetCustomValue(_page.Styled, s.Index, property, out string animated))
        {
            // CSS Transitions 1 §3: a running transition of a custom property shows its current value.
            return animated;
        }

        // A letter box keeps no cascade of its own to read custom properties from.
        if (!s.IsNull && (pseudo == PseudoElementTarget.None || boxed)
            && !(pseudo == PseudoElementTarget.FirstLetter && property.StartsWith("--", StringComparison.Ordinal))
            && _queries.GetResolvedValue(s, property) is { } used)
        {
            return used;
        }

        // HTML section 15.3.1: the engine's own rule, which the cascade does not hold, also for a noscript that has no styled node.
        if (HostRunsScripts && pseudo == PseudoElementTarget.None && element.Namespace == ElementNamespace.Html && element.LocalName == "noscript"
            && property.Equals("display", StringComparison.OrdinalIgnoreCase))
        {
            return "none";
        }

        // No styled node (display: none, or a pseudo-element that generates nothing), or a property the engine does not compute.
        StyleSource styles = _live is not null ? new StyleSource(_live) : new StyleSource(_view);
        ComputedStyle? computed = pseudo == PseudoElementTarget.None
            ? styles.GetStyle(element)
            : styles.GetPseudoStyle(element, pseudo switch
            {
                PseudoElementTarget.Before => PseudoElementKind.Before,
                PseudoElementTarget.After => PseudoElementKind.After,
                PseudoElementTarget.Placeholder => PseudoElementKind.Placeholder,
                PseudoElementTarget.Selection => PseudoElementKind.Selection,
                PseudoElementTarget.Picker => PseudoElementKind.Picker,
                PseudoElementTarget.PickerIcon => PseudoElementKind.PickerIcon,
                PseudoElementTarget.Checkmark => PseudoElementKind.Checkmark,
                PseudoElementTarget.Marker => PseudoElementKind.Marker,
                PseudoElementTarget.Backdrop => PseudoElementKind.Backdrop,
                PseudoElementTarget.FirstLetter => PseudoElementKind.FirstLetter,
                _ => throw new ArgumentOutOfRangeException(nameof(pseudo)),
            });
        if (pseudo == PseudoElementTarget.Marker && styles.GetStyle(element) is { } item
            && item.GetComputedValue("display")?.Contains("list-item", StringComparison.Ordinal) == true)
        {
            return MarkerValue(element, item, computed, property);
        }

        if (computed is null && pseudo is PseudoElementTarget.Placeholder or PseudoElementTarget.Selection or PseudoElementTarget.FirstLetter)
        {
            return UnstyledPseudoValue(styles.GetStyle(element), property);
        }

        if (computed is not null && pseudo == PseudoElementTarget.None && element.Namespace == ElementNamespace.Svg && SvgTransformValue(element, computed, property) is { } used2)
        {
            return used2;
        }

        // CSSOM "resolved value": without a box a size is the computed value, and a computed length is absolute (CSS Values 4 section 6).
        if (computed is not null && property is "width" or "height" or "min-width" or "min-height" or "max-width" or "max-height" or "flex-basis"
            && computed.LoneSizeInPixels(property) is { } size)
        {
            return size;
        }

        // CSS2 §9.7: an absolutely positioned box does not float, which holds for the computed value of an element without a box too.
        if (computed is not null && property == "float" && computed.GetComputedValue("position") is "absolute" or "fixed")
        {
            return "none";
        }

        return computed is null ? string.Empty : WithAbsoluteImages(property, computed.GetComputedValue(property));
    }

    // The box of the element's ::first-letter; the null node when no rule styles one or the element has no letter of its own.
    private StyledNode FirstLetterBox(Node element, StyledNode s)
    {
        if (s.IsNull)
        {
            return default;
        }

        StyleSource styles = _live is not null ? new StyleSource(_live) : new StyleSource(_view);
        return styles.GetPseudoStyle(element, PseudoElementKind.FirstLetter) is null ? default : _page.Styled.FindFirstLetter(s);
    }

    // CSS Values 4 section 4.5: the address in a computed url() is absolute. The cascade gives it as written.
    private string WithAbsoluteImages(string property, string value)
    {
        if (!(property.Equals("background-image", StringComparison.OrdinalIgnoreCase) || property.Equals("list-style-image", StringComparison.OrdinalIgnoreCase)
            || property.Equals("border-image-source", StringComparison.OrdinalIgnoreCase) || property.Equals("mask-image", StringComparison.OrdinalIgnoreCase)))
        {
            return value;
        }

        ComputedValueText.UrlBase = _page.Styled.DocumentBaseUrl;
        try
        {
            return ComputedValueText.AbsoluteUrls(value);
        }
        finally
        {
            ComputedValueText.UrlBase = null;
        }
    }

    // The ::marker of a list item: its box's size, and what the user agent gives it, which the cascade does not hold (CSS Lists 3
    // section 3.1, CSS Pseudo-Elements 4 section 4.1).
    private string MarkerValue(Node element, ComputedStyle item, ComputedStyle? marker, string property)
    {
        string name = property.ToLowerInvariant();
        switch (name)
        {
            case "width" or "height":
                StyledNode box = _page.Styled.FindBySource(element.Index);
                for (box = box.IsNull ? box : box.FirstChild; !box.IsNull && box.Kind != StyledNodeKind.Marker; box = box.NextSibling)
                {
                }

                var r = box.IsNull ? default : _queries.MarkerClientRect(box);
                if (r.Width <= 0 && r.Height <= 0)
                {
                    return "auto"; // no marker box
                }

                double zoom = _queries.CurrentCssZoom(box);
                return ((name == "width" ? r.Width : r.Height) / zoom).ToString("0.###", CultureInfo.InvariantCulture) + "px";
            case "display":
                // An outside marker is a block container, an inside one an inline box (CSS Lists 3 section 3.1).
                return item.GetComputedValue("list-style-position") == "inside" ? "inline" : "inline-block";
            case "text-indent":
                return "0px"; // the user agent's rule is important
            case "unicode-bidi" or "text-transform" or "font-variant-numeric"
                when marker is null || !marker.IsDeclared(name) || marker.GetSpecified(name).Keyword == CssWideKeyword.Revert:
                return name == "unicode-bidi" ? "isolate" : name == "text-transform" ? "none" : "tabular-nums";
            default:
                return marker is not null ? marker.GetComputedValue(property) ?? string.Empty : UnstyledPseudoValue(item, property);
        }
    }

    // CSSOM section 9 with CSS Transforms 1 section 6: an element inside an inline svg has no box, but it has a reference box, so transform
    // resolves to a matrix and the origins to lengths. Null for every other property and where the element is not in a drawing.
    private string? SvgTransformValue(Node element, ComputedStyle computed, string property)
    {
        bool matrix = property.Equals("transform", StringComparison.OrdinalIgnoreCase);
        bool perspective = property.Equals("perspective-origin", StringComparison.OrdinalIgnoreCase);
        if (!matrix && !perspective && !property.Equals("transform-origin", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!_page.TryComputeValues(computed, out ComputedValues v) || (matrix && v.Transform.IsNone)
            || !_queries.TrySvgReferenceBox(element, v.TransformBox, out double width, out double height))
        {
            return null;
        }

        if (matrix)
        {
            return ComputedValueText.TransformText(v.Transform, width, height);
        }

        // SVG 2 section 8: the user agent style sheet puts the origin of an element of a drawing at 0 0 unless it is written.
        if (!perspective && !computed.IsDeclared("transform-origin"))
        {
            return "0px 0px";
        }

        PositionSpec origin = perspective ? v.PerspectiveOrigin : v.TransformOrigin;
        double x = origin.X.Resolve(width), y = origin.Y.Resolve(height);
        string text = SerializedText.Px(x) + " " + SerializedText.Px(y);
        return !perspective && v.TransformOriginZ != 0 ? text + " " + SerializedText.Px(v.TransformOriginZ) : text;
    }

    // CSS Pseudo 4 §3 (highlight inheritance) and §4.2 (::placeholder): a highlight or placeholder that no rule styles still has a computed
    // style. An inherited property takes the originating element's value; any other takes its initial value, which for a colour that is
    // `transparent` reads as rgba(0, 0, 0, 0) (CSSOM §6.7.2).
    private static string UnstyledPseudoValue(ComputedStyle? owner, string property)
    {
        if (owner is null)
        {
            return string.Empty;
        }

        if (property.StartsWith("--", StringComparison.Ordinal) || !PropertyTable.TryGet(property, out PropertyInfo? info) || info.Inherited == PropertyInheritance.Yes)
        {
            return owner.GetComputedValue(property);
        }

        return info.InitialText switch
        {
            "transparent" => "rgba(0, 0, 0, 0)",
            "currentcolor" or "currentColor" => owner.GetComputedValue("color"),
            null => string.Empty,
            _ => info.InitialKind == PropertyInitialKind.Value ? info.InitialText : owner.GetComputedValue(property),
        };
    }

    /// <summary><see cref="GetResolvedValue(Node, string, PseudoElementTarget)"/> for a node of the mutable document; pending edits are shown first.</summary>
    /// <param name="element">An element of the document.</param>
    /// <param name="property">A property name.</param>
    /// <param name="pseudo">The generated box to ask about.</param>
    /// <returns>The value; null for a node that is not an attached element.</returns>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    public string? GetResolvedValue(MutableNode element, string property, PseudoElementTarget pseudo = PseudoElementTarget.None) =>
        GetResolvedValue(NodeOf(element), property, pseudo);
}
