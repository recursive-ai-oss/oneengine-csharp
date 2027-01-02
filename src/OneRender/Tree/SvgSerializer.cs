using System.Globalization;
using System.Numerics;
using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

/// <summary>
/// Writes an inline <c>&lt;svg&gt;</c> element and its subtree as XML so the SVG renderer can read it. The walk is iterative
/// and bounded by a node count and a size, so a hostile document costs a bounded amount of work.
/// </summary>
internal static partial class SvgSerializer
{
    /// <summary>The most nodes one inline svg may have.</summary>
    public const int MaxNodes = 20_000;

    /// <summary>The largest serialization, in characters.</summary>
    public const int MaxChars = 1 << 20;

    /// <summary>Serializes <paramref name="root"/>; null when the subtree has too many nodes or is too large.</summary>
    public static string? Serialize(Node root, StringBuilder sb, StyleSource styles = default, ColorValue rootColor = default, bool dark = false, Func<Node, ComputedStyle, string?>? motion = null, List<SvgPercentTransform>? percent = null, bool skipFilterRegion = false, SvgLengthEnv? lengths = null, Func<Node, ComputedStyle?>? visitedStyle = null, Func<Node, bool>? rootChildFilter = null, bool referenced = false, string? idOverride = null, Func<Node, ComputedStyle, int>? styleOf = null, Action<Node, ComputedStyle>? visit = null, Func<Node, StyledTree.SvgMotionState?>? animated = null, Func<Node, ComputedStyle, int, (string Defs, string Url)?>? cssMask = null, Func<Node, Animation.Smil.SmilOverride?>? smil = null, Func<Node, (double Width, double Height, double Ratio)?>? pictureSize = null, Func<Node, ComputedStyle>? cascade = null, Func<Node, string?>? retarget = null, string? shadowColor = null, SvgWriteCache? cache = null)
    {
        // A copy of a referenced element is written as a child is: nothing it inherits where it stands, so that it inherits from its use.
        int rootIndex = referenced ? -1 : root.Index;
        sb.Clear();
        int percentFrom = percent?.Count ?? 0;
        int nodes = 0, clips = 0, masks = 0;
        int taintedFilter = -1;
        HashSet<int>? passThrough = null;
        TransformReference(root, styles.IsNull ? null : styles.GetStyle(root), out double refW, out double refH);
        // An outermost svg without a view box whose size only layout knows: percentages are filled in when it is painted.
        bool unsized = !referenced && root.LocalName == "svg" && (refW == 0 || refH == 0) && root.GetAttribute("viewBox") is null;
        // Colours of visited links are a second writing of the same elements, which is not kept.
        if (visitedStyle is not null || shadowColor is not null || referenced || idOverride is not null || styles.IsNull)
        {
            cache = null;
        }

        cache?.Begin(rootColor, dark, refW, refH, unsized, root.Document!.Mode == QuirksMode.Quirks);
        Node n = root;
        while (true)
        {
            if (++nodes > MaxNodes || sb.Length > MaxChars)
            {
                return null;
            }

            bool descend = false;
            if (rootChildFilter is not null && n.Kind == NodeKind.Element && n.Index != root.Index && n.Parent.Index == root.Index && !rootChildFilter(n))
            {
                // A piece of the drawing: the root's other children belong to another piece (see HtmlFrontEnd.Foreign.cs).
                goto advance;
            }

            // A shadow's copy repeats what is painted, not the sheets inside it.
            if (shadowColor is not null && n.Kind == NodeKind.Element && n.LocalName == "style")
            {
                goto advance;
            }

            if (n.Kind == NodeKind.Element)
            {
                StyledTree.SvgMotionState? moving = animated?.Invoke(n);
                Animation.Smil.SmilOverride? timed = smil?.Invoke(n);
                ComputedStyle? cascaded = !styles.IsNull && n.Namespace == ElementNamespace.Svg ? cascade?.Invoke(n) ?? styles.GetStyle(n) : null;
                Dictionary<string, string>? overrides = WithTimed(moving?.Animated, timed?.Properties, cascaded);

                // A tag that depends on nothing around the element is taken over from the last writing while the element stands as it was.
                bool keep = cache is { Resting: false } && cascaded is not null && n.Index != rootIndex && moving is null && timed is null;
                if (keep && cache!.TryAppend(sb, n, cascaded!, out bool clipped))
                {
                    clips += clipped ? 1 : 0;
                    visit?.Invoke(n, cascaded!);
                    goto content;
                }

                bool clip = false;

                // A CSS shape in clip-path on an SVG element becomes a <clipPath> written ahead of it.
                string? shapeClip = null;
                if (n.Namespace == ElementNamespace.Svg && n.Index != rootIndex)
                {
                    string? written = null;
                    if (overrides is not null && overrides.TryGetValue("clip-path", out string? running))
                    {
                        written = running;
                    }
                    else if (cascaded is not null && cascaded.IsDeclared(ClipPathId) && cascaded.GetValue(ClipPathId) is { IsInitial: false } cv)
                    {
                        written = cv.Text;
                    }
                    else if (StyleDeclarationValue(n.GetAttribute("style"), "clip-path") is { } inline)
                    {
                        written = inline;
                    }
                    else if (n.GetAttribute("clip-path") is { } attr)
                    {
                        written = attr;
                    }

                    if (written is not null)
                    {
                        // A reference or none takes a serial and nothing else; a shape is worked out from the element's surroundings.
                        clip = true;
                        keep &= IsReference(written);
                        var defs = new StringBuilder();
                        if (SvgShapeClips.TryLower(n, written, ++clips, defs, out string clipId, styles))
                        {
                            sb.Append("<defs>").Append(defs).Append("</defs>");
                            shapeClip = "url(#" + clipId + ")";
                        }
                    }
                }

                // Masking 1 §6: the CSS mask layers of an SVG element become a <mask> written ahead of it.
                string? maskUrl = null;
                if (cssMask is not null && cascaded is not null && n.Index != rootIndex && MayHaveCssMask(cascaded)
                    && cssMask(n, cascaded, ++masks) is { } mask)
                {
                    sb.Append(mask.Defs);
                    maskUrl = mask.Url;
                }

                if (visit is not null && cascaded is not null)
                {
                    visit(n, cascaded);
                }

                if (n.Index != rootIndex && IsContents(n, styles))
                {
                    AppendHoisted(sb, n, cascaded, rootColor, dark);
                    Node firstChild = n.FirstChild;
                    if (firstChild.IsNull)
                    {
                        sb.Append("</").Append(HoistedName(n)).Append('>');
                    }
                    else
                    {
                        n = firstChild;
                        continue;
                    }

                    goto advance;
                }

                // A text with unblurred shadows is written once per shadow ahead of itself.
                bool shadowsCopied = false;
                if (shadowColor is null && !unsized && cascaded is not null && n.Index != rootIndex
                    && ShadowCopies(n, cascaded, styles, dark, lengths) is { } shadows)
                {
                    int before = sb.Length;
                    shadowsCopied = AppendShadowCopies(sb, n, shadows, styles, rootColor, dark, lengths, cascade, animated, smil);
                    if (!shadowsCopied)
                    {
                        sb.Length = before;
                    }
                }

                int tagStart = sb.Length;
                int lowered0 = lengths?.Lowerings ?? 0;
                sb.Append('<').Append(n.LocalName);
                // Motion Path 1 §2.7: an svg element with an offset path gets its offset transform as a transform attribute, in front of
                // the element's own transform (Transforms 2 §6: offset comes before transform).
                // The matrix already includes the transform origin, so the renderer's own transform-origin handling is switched off.
                string? offsetTransform = null;
                if (motion is not null && !styles.IsNull && n.Index != rootIndex && n.Namespace == ElementNamespace.Svg)
                {
                    ComputedStyle cs = styles.GetStyle(n);
                    if (cs.IsDeclared(OffsetPathId) || cs.IsDeclared(OffsetId))
                    {
                        offsetTransform = motion(n, cs);
                    }
                }

                // SVG Animations 2, animateMotion: the supplemental transform applies outside the element's own.
                if (timed?.Motion is { } along)
                {
                    offsetTransform = offsetTransform is null ? along : along + " " + offsetTransform;
                }

                // SVG 2 §10.4: x, y, width, height, rx, ry, cx, cy and r are CSS properties on the shapes that have them, and CSS Transforms 1
                // §2 makes transform one for every SVG element; a declaration from the cascade or a style attribute beats the attribute of that name.
                // The outermost svg of an inline drawing is a CSS box: the painter applies its transform and effects, so the renderer must not
                // apply them again.
                bool boxed = n.Index == rootIndex && !referenced && n.LocalName == "svg"
                    && (n.Parent.Namespace != ElementNamespace.Svg || n.Parent.LocalName == "foreignObject");
                string? cssTransform = null;
                bool cssTransformDeclared = false;
                // A clipPath serialized as a definition of its own has no box the painter could transform, so its CSS transform goes in the markup.
                bool cssCarried = n.Index != rootIndex || n.LocalName == "clipPath";
                bool originApplied = false;
                bool ofViewport = false;
                List<(string Name, string Value)>? geometry = null;
                if (cascaded is not null && cssCarried)
                {
                    cssTransformDeclared = CssTransform(cascaded, n.GetAttribute("transform"), refW, refH, out cssTransform, out originApplied);
                    ofViewport = unsized && cssTransform is not null && n.Index != rootIndex;
                    geometry = CssGeometry(cascaded, n.LocalName, timed?.Attributes);
                }

                if (overrides is not null && n.Index != rootIndex)
                {
                    geometry = WithAnimatedGeometry(geometry, overrides, n.LocalName);
                }

                if (pictureSize is not null && n.Index != rootIndex && n.Namespace == ElementNamespace.Svg && n.LocalName == "image")
                {
                    geometry = WithPictureSize(n, geometry, pictureSize);
                }

                // A transform about the element's own bounds (or with a part the renderer does not read) is worked out from the finished
                // markup; until then the element carries what that needs.
                string? marker = null;
                if (styleOf is not null && cascaded is not null && n.Index != rootIndex && n.Namespace == ElementNamespace.Svg && offsetTransform is null
                    && NeedsOwnTransform(n, cascaded, cssTransformDeclared, cssTransform, unsized))
                {
                    marker = string.Create(CultureInfo.InvariantCulture, $"{styleOf(n, cascaded)}|{(cssTransformDeclared ? "c" : "")}{(cascaded.IsDeclared(TransformOriginId) ? "o" : "")}|{(cssTransformDeclared ? null : n.GetAttribute("transform"))?.Replace('|', ' ')}|{n.GetAttribute("transform-origin")?.Replace('|', ' ')}");
                    // Transforms 2 §7: the perspective of the outermost svg reaches its child elements. Without a view box its lengths
                    // are user units, which is the only case handled.
                    if (n.Parent.Index == rootIndex && styles.GetStyle(n.Parent) is { } outer && outer.IsDeclared(PerspectiveId) && n.Parent.GetAttribute("viewBox") is null)
                    {
                        marker = string.Create(CultureInfo.InvariantCulture, $"{marker}|{styleOf(n.Parent, outer)}");
                    }

                    cssTransformDeclared = true;
                    cssTransform = null;
                    originApplied = true;
                }

                // An animated transform, or origin, is worked out the same way from the animated values.
                if (moving is { Transforms: true } && cascaded is not null && n.Index != rootIndex && offsetTransform is null)
                {
                    bool declared = moving.TransformDeclared || cascaded.IsDeclared(TransformId);
                    bool origin = moving.OriginDeclared || cascaded.IsDeclared(TransformOriginId);
                    marker = string.Create(CultureInfo.InvariantCulture, $"{moving.AnimatedStyle.Index}|{(declared ? "c" : "")}{(origin ? "o" : "")}|{(declared ? null : n.GetAttribute("transform"))?.Replace('|', ' ')}|{n.GetAttribute("transform-origin")?.Replace('|', ' ')}");
                    cssTransformDeclared = true;
                    cssTransform = null;
                    originApplied = true;
                }

                bool styled = false;
                if (cascaded is not null)
                {
                    styled = AppendCascadedStyle(sb, cascaded, n, n.Index == rootIndex, rootColor, dark, shapeClip, Trailer(offsetTransform, shadowColor is not null ? ShadowPaint(n, styles, shadowColor) : shadowsCopied ? "text-shadow:none" : null), dropOwnTransform: boxed || cssTransformDeclared, boxed: boxed, dropOwnOrigin: originApplied, lengths: lengths, visited: visitedStyle?.Invoke(n), animated: overrides, dropMask: maskUrl is not null);
                }

                // Filter Effects 1 §15.1: a displacement map fed a tainted map passes its input through, which is what a scale of 0 does.
                bool noDisplacement = false;
                if (n.LocalName == "feDisplacementMap" && n.Parent.Kind == NodeKind.Element && n.Parent.LocalName == "filter")
                {
                    if (n.Parent.Index != taintedFilter)
                    {
                        taintedFilter = n.Parent.Index;
                        passThrough = SvgFilterTaint.PassThrough(n.Parent, styles);
                    }

                    noDisplacement = passThrough?.Contains(n.Index) == true;
                    if (noDisplacement)
                    {
                        sb.Append(" scale=\"0\"");
                    }
                }

                foreach (Attr a in n.Attributes)
                {
                    // The mark of the copies written here is never taken from the document.
                    if (a.QualifiedName == HtmlFrontEnd.SvgCopyMarker)
                    {
                        continue;
                    }

                    if (shadowColor is not null && a.QualifiedName == "id")
                    {
                        continue;
                    }

                    if (noDisplacement && a.QualifiedName == "scale")
                    {
                        continue;
                    }

                    if (idOverride is not null && n.Index == root.Index && a.QualifiedName == "id")
                    {
                        sb.Append(" id=\"");
                        Escape(sb, idOverride, true);
                        sb.Append('"');
                        continue;
                    }

                    if (retarget is not null && n.LocalName == "use" && a.QualifiedName is "href" or "xlink:href" && retarget(n) is { } now)
                    {
                        sb.Append(' ').Append(a.QualifiedName).Append("=\"");
                        Escape(sb, now, true);
                        sb.Append('"');
                        continue;
                    }

                    if (maskUrl is not null && a.QualifiedName == "mask")
                    {
                        continue;
                    }

                    if (geometry is not null && IsOverridden(geometry, a.QualifiedName))
                    {
                        continue;
                    }

                    // The attribute is the box's transform too (CSS Transforms 1 section 7), so the painter has it already.
                    // SVG 2 section 8.5: a transform attribute that does not follow the grammar is ignored; the renderer of the markup reads it loosely.
                    string? animatedText = timed?.Attributes?.GetValueOrDefault(a.QualifiedName == "xlink:href" ? "href" : a.QualifiedName);
                    if (a.QualifiedName == "transform" && !SvgTransformSyntax.IsValid(animatedText ?? a.Value.ToString()))
                    {
                        continue;
                    }

                    if ((cssTransformDeclared || (boxed && cascaded is not null)) && (a.QualifiedName == "transform" || (cssTransformDeclared && a.QualifiedName == PaintServerTransform(n.LocalName))))
                    {
                        continue;
                    }

                    // The matrix written below already turns about the origin; the renderer would turn about it a second time.
                    if (originApplied && a.QualifiedName is "transform-origin" or "transform-box")
                    {
                        continue;
                    }

                    // The box of the outermost svg paints its own background; the renderer would lay a second one over it.
                    if (boxed && !styled && a.QualifiedName == "style")
                    {
                        string kept = WithoutDeclarations(a.Value.ToString(), BoxBackground);
                        if (kept.Length > 0)
                        {
                            sb.Append(" style=\"");
                            Escape(sb, kept, true);
                            sb.Append('"');
                        }

                        continue;
                    }

                    if (!styled && cssTransformDeclared && a.QualifiedName == "style")
                    {
                        // The attribute written below carries the transform; the renderer would apply the raw declaration on top of it.
                        string rest = WithoutDeclarations(a.Value.ToString(), ["transform"]);
                        if (originApplied)
                        {
                            rest = WithoutDeclarations(rest, ["transform-origin", "transform-box"]);
                        }

                        if (rest.Length > 0)
                        {
                            sb.Append(" style=\"");
                            Escape(sb, rest, true);
                            sb.Append('"');
                        }

                        continue;
                    }

                    if (offsetTransform is not null && a.QualifiedName == "transform")
                    {
                        offsetTransform += " " + (animatedText ?? a.Value.ToString());
                        continue;
                    }

                    if (boxed && cascaded is not null && Array.IndexOf(BoxEffects, a.QualifiedName) >= 0)
                    {
                        continue;
                    }

                    if (styled && a.QualifiedName == "style")
                    {
                        continue; // merged into the style written above
                    }

                    // A filter's region is resolved by the painter against the filtered box, then written back in user units.
                    if (skipFilterRegion && n.Index == rootIndex && a.QualifiedName is "x" or "y" or "width" or "height" or "filterUnits")
                    {
                        continue;
                    }

                    if (shapeClip is not null && a.QualifiedName == "clip-path")
                    {
                        sb.Append(" clip-path=\"").Append(shapeClip).Append('"');
                        continue;
                    }

                    sb.Append(' ').Append(a.QualifiedName).Append("=\"");
                    string shown = animatedText ?? a.Value.ToString();
                    if (cascaded is not null && IsLengthAttribute(a.QualifiedName, n.Index == rootIndex))
                    {
                        shown = SubstituteVar(shown, a.QualifiedName, cascaded, n);
                    }

                    string? lowered = lengths is not null && cascaded is not null && IsLengthAttribute(a.QualifiedName, n.Index == rootIndex)
                        ? lengths.Lower(shown, a.QualifiedName == "font-size" ? cascaded.Parent?.FontSizePx ?? lengths.FontSize : cascaded.FontSizePx)
                        : null;
                    shown = lowered ?? shown;
                    Escape(sb, a.QualifiedName is "fill-opacity" or "stroke-opacity" ? InAlphaSteps(shown) : shown, true);
                    sb.Append('"');
                }

                // Attributes an animation gives an element that did not have them.
                if (timed?.Attributes is { } added)
                {
                    foreach ((string name, string value) in added)
                    {
                        if (n.HasAttribute(name) || (name == "href" && n.HasAttribute("xlink:href")) || (geometry is not null && IsOverridden(geometry, name))
                            || !IsAttributeName(name) || name == HtmlFrontEnd.SvgCopyMarker || (name == "transform" && (cssTransformDeclared || !SvgTransformSyntax.IsValid(value))))
                        {
                            continue;
                        }

                        if (name == "transform" && offsetTransform is not null)
                        {
                            offsetTransform += " " + value;
                            continue;
                        }

                        sb.Append(' ').Append(name).Append("=\"");
                        Escape(sb, value, true);
                        sb.Append('"');
                    }
                }

                if (geometry is not null)
                {
                    foreach ((string name, string value) in geometry)
                    {
                        sb.Append(' ').Append(name).Append("=\"");
                        Escape(sb, (cascaded is null ? null : lengths?.Lower(value, cascaded.FontSizePx)) ?? value, true);
                        sb.Append('"');
                    }
                }

                if (maskUrl is not null)
                {
                    sb.Append(" mask=\"");
                    Escape(sb, maskUrl, true);
                    sb.Append('"');
                }

                if (cascaded is not null && n.Index != rootIndex)
                {
                    AppendOutline(sb, cascaded, dark, lengths);
                }

                if (marker is not null)
                {
                    sb.Append(' ').Append(Interaction.SvgHitScene.TransformMarker[0]).Append("=\"");
                    Escape(sb, marker, true);
                    sb.Append('"');
                }

                if (cssTransform is not null)
                {
                    if (offsetTransform is null)
                    {
                        // SVG 2 section 13: the transform property of a paint server is what its own transform attribute states.
                        // Held beside the markup under where its element is being written; counted into elements at the end.
                        if (ofViewport && percent is not null && PaintServerTransform(n.LocalName) is null && PercentTerms(cascaded!, sb.Length) is { } terms)
                        {
                            percent.Add(terms);
                        }

                        sb.Append(' ').Append(PaintServerTransform(n.LocalName) ?? "transform").Append("=\"");
                        Escape(sb, cssTransform, true);
                        sb.Append('"');
                    }
                    else
                    {
                        offsetTransform += " " + cssTransform;
                    }
                }

                if (offsetTransform is not null)
                {
                    sb.Append(" transform=\"");
                    Escape(sb, offsetTransform, true);
                    sb.Append('"');
                }

                // HTML's parser leaves xlink:href in its own namespace without a declaration; the XML the renderer reads needs one.
                if (n.Index == rootIndex && !n.HasAttribute("xmlns:xlink"))
                {
                    sb.Append(" xmlns:xlink=\"http://www.w3.org/1999/xlink\"");
                }

                // Whoever draws the markup sees it at its zoomed size; a non-scaling stroke is zoomed all the same, so the factor goes along.
                if (n.Index == rootIndex && lengths is { Zoom: not 1 })
                {
                    sb.Append(" data-or-zoom=\"").Append(lengths.Zoom.ToString("R", CultureInfo.InvariantCulture)).Append('"');
                }

                // Lengths resolved against the page, and a transform worked out from the finished drawing, are made afresh each time.
                if (keep && IsSelfContained(n, cascaded!) && marker is null && offsetTransform is null && !ofViewport && (lengths?.Lowerings ?? 0) == lowered0)
                {
                    cache!.Keep(sb, tagStart, n, cascaded!, clip);
                }

            content:
                Node first = n.FirstChild;
                if (first.IsNull)
                {
                    sb.Append("/>");
                }
                else
                {
                    sb.Append('>');
                    n = first;
                    descend = true;
                }
            }
            else if (n.Kind == NodeKind.Text)
            {
                // A text element that display: contents hoisted leaves bare character data in a container, which is not rendered.
                if (!(n.Parent.Kind == NodeKind.Element && n.Parent.Index != rootIndex && n.Parent.LocalName == "text" && IsContents(n.Parent, styles)))
                {
                    // The cascade has put each element's transform on it already; a sheet the renderer reads would apply it again, over it and
                    // about another origin.
                    bool sheet = !styles.IsNull && n.Parent is { Namespace: ElementNamespace.Svg, LocalName: "style" };
                    if (!sheet && !styles.IsNull && n.Parent is { Namespace: ElementNamespace.Svg, LocalName: "text" or "tspan" or "textPath" or "a" } holder
                        && styles.GetStyle(holder)?.GetValue("text-transform") is { IsInitial: false } cased && Cased(n.Data.ToString(), cased.Text.Trim()) is { } shown)
                    {
                        Escape(sb, shown, false);
                    }
                    else
                    {
                        Escape(sb, sheet ? WithoutTransformDeclarations(n.Data.ToString()) : n.Data, false);
                    }
                }
            }

            if (descend)
            {
                continue;
            }

        advance:
            // Advance: next sibling, or up (closing each parent) until the root is closed.
            while (true)
            {
                if (n.Index == root.Index)
                {
                    cache?.End(nodes);
                    return Finish(sb, percent, percentFrom);
                }

                Node next = n.NextSibling;
                if (!next.IsNull)
                {
                    n = next;
                    break;
                }

                n = n.Parent;
                sb.Append("</").Append(n.Index != rootIndex && IsContents(n, styles) ? HoistedName(n) : n.LocalName).Append('>');
                if (n.Index == root.Index)
                {
                    cache?.End(nodes);
                    return Finish(sb, percent, percentFrom);
                }
            }
        }
    }

    // False for the elements whose tag is made from more than their attributes and computed style: what they name, show or sit beside.
    private static bool IsSelfContained(Node n, ComputedStyle style) =>
        n.LocalName is not ("use" or "image" or "feDisplacementMap")
        && !style.IsDeclared(OffsetPathId) && !style.IsDeclared(OffsetId) && !MayHaveCssMask(style)
        && (n.LocalName != "text" || style.GetValue(TextShadowId) is not { IsInitial: false });

    private static bool IsReference(string clip)
    {
        ReadOnlySpan<char> value = clip.AsSpan().Trim();
        return value.StartsWith("url(", StringComparison.OrdinalIgnoreCase) || value.Equals("none", StringComparison.OrdinalIgnoreCase);
    }

    // CSS Display 4 §2.5 (unbox-svg): an SVG container, text content child or use element with display: contents is stripped from the
    // formatting tree and its contents stand in its place; any other SVG element with it computes to none and is left as written.
    // The style sheet text without its transform declarations; the text itself when it has none. One pass: a declaration begins after a brace
    // or a semicolon, and ends at the next semicolon or closing brace outside brackets and strings.
    internal static string WithoutTransformDeclarations(string css)
    {
        StringBuilder? kept = null;
        int copied = 0, depth = 0, round = 0;
        int start = -1; // where a transform declaration being skipped began
        bool atStart = false;
        for (int i = 0; i < css.Length; i++)
        {
            char c = css[i];
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                int close = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? css.Length : close + 1;
            }
            else if (c is '"' or '\'')
            {
                for (i++; i < css.Length && css[i] != c && css[i] != '\n'; i++)
                {
                    i += css[i] == '\\' ? 1 : 0;
                }

                atStart = false;
            }
            else if (c == '(')
            {
                round++;
            }
            else if (c == ')')
            {
                round = Math.Max(0, round - 1);
            }
            else if (round == 0 && c is '{' or '}' or ';')
            {
                if (start >= 0 && c != '{')
                {
                    (kept ??= new StringBuilder(css.Length)).Append(css, copied, start - copied);
                    copied = i;
                }

                start = -1;
                depth = Math.Max(0, depth + (c == '{' ? 1 : c == '}' ? -1 : 0));
                atStart = depth > 0;
            }
            else if (atStart && !char.IsWhiteSpace(c))
            {
                atStart = false;
                start = NamesTransform(css.AsSpan(i)) ? i : -1;
            }
        }

        return kept is null ? css : kept.Append(css, copied, css.Length - copied).ToString();
    }

    private static bool NamesTransform(ReadOnlySpan<char> declaration)
    {
        int colon = 0;
        while (colon < declaration.Length && (char.IsAsciiLetter(declaration[colon]) || declaration[colon] == '-'))
        {
            colon++;
        }

        ReadOnlySpan<char> name = declaration[..colon];
        if (!declaration[colon..].TrimStart().StartsWith(":"))
        {
            return false;
        }

        foreach (string property in (ReadOnlySpan<string>)["transform", "transform-origin", "transform-box", "translate", "rotate", "scale"])
        {
            if (name.Equals(property, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // The name came from a document's attributeName: only a plain XML name is written into the markup.
    private static bool IsAttributeName(string name)
    {
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
            {
                return false;
            }
        }

        return name.Length > 0 && char.IsAsciiLetter(name[0]);
    }

    // The animation elements' properties join those of CSS animations, which win; neither beats an important declaration.
    private static Dictionary<string, string>? WithTimed(Dictionary<string, string>? animated, Dictionary<string, string>? timed, ComputedStyle? cascaded)
    {
        if (timed is null || cascaded is null)
        {
            return animated;
        }

        var merged = new Dictionary<string, string>(timed, StringComparer.Ordinal);
        foreach (string name in timed.Keys)
        {
            if (cascaded.GetValue(name) is { Source.IsImportant: true })
            {
                merged.Remove(name);
            }
        }

        foreach ((string name, string value) in animated ?? [])
        {
            merged[name] = value;
        }

        return merged;
    }

    // CSS Text 3 section 2.1, for the text of an SVG drawing: the renderer draws the characters it is given. Null when the value changes
    // nothing here.
    private static string? Cased(string text, string value)
    {
        bool upper = value.StartsWith("uppercase", StringComparison.OrdinalIgnoreCase);
        bool lower = value.StartsWith("lowercase", StringComparison.OrdinalIgnoreCase);
        bool capitalize = value.StartsWith("capitalize", StringComparison.OrdinalIgnoreCase);
        if (!upper && !lower && !capitalize)
        {
            return null;
        }

        var shown = new StringBuilder(text.Length);
        Span<char> mapped = stackalloc char[Text.CaseMapping.MaxMapped];
        bool inWord = false;
        for (int i = 0; i < text.Length;)
        {
            Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int used);
            int cp = rune.Value;
            i += used;
            int n = upper ? Text.CaseMapping.Upper(cp, default, mapped)
                : lower ? Text.CaseMapping.Lower(cp, default, false, false, mapped)
                : !inWord && Rune.IsLetter(rune) ? Text.CaseMapping.Title(cp, default, mapped)
                : rune.EncodeToUtf16(mapped);
            inWord = Rune.IsLetterOrDigit(rune) || cp is '\'' or 0x2019;
            shown.Append(mapped[..n]);
        }

        return shown.ToString();
    }

    private static bool MayHaveCssMask(ComputedStyle style) => style.IsDeclared(MaskImageId) || style.IsDeclared(MaskId);

    private static bool IsContents(Node n, StyleSource styles)
    {
        if (n.Kind != NodeKind.Element || n.Namespace != ElementNamespace.Svg || n.LocalName is not ("g" or "svg" or "a" or "text" or "tspan" or "use"))
        {
            return false;
        }

        string? text = null;
        if (!styles.IsNull && styles.GetStyle(n) is { } cs && cs.IsDeclared(DisplayId) && cs.GetValue(DisplayId) is { IsInitial: false } v)
        {
            text = v.Text;
        }
        else
        {
            text = StyleDeclarationValue(n.GetAttribute("style"), "display") ?? n.GetAttribute("display");
        }

        return text is not null && text.Trim().Equals("contents", StringComparison.OrdinalIgnoreCase);
    }

    // What a hoisted element is written as: a plain group for containers (a text element's own placement is gone with its box), the
    // same element for those that only make sense in the text or reference they sit in.
    private static string HoistedName(Node n) => n.LocalName is "tspan" or "use" ? n.LocalName : "g";

    // The start tag of a hoisted element. Properties that are not inherited (opacity, filter, transform, clip-path, mask and the like)
    // and the element's own placement (x, y, dx, dy) belong to the box it no longer has, so only inherited values pass to the contents.
    // A use keeps its reference and offset: its shadow tree is what takes its place.
    private static void AppendHoisted(StringBuilder sb, Node n, ComputedStyle? cascaded, ColorValue rootColor, bool dark)
    {
        sb.Append('<').Append(HoistedName(n));
        if (cascaded is not null)
        {
            AppendCascadedStyle(sb, cascaded, n, false, rootColor, dark, inheritedOnly: true);
        }

        {
            foreach (Attr a in n.Attributes)
            {
                // Presentation attributes of inherited properties still reach the contents.
                bool inherited = Array.IndexOf(CascadedProperties, a.QualifiedName) >= 0 && Array.IndexOf(NotInherited, a.QualifiedName) < 0;
                if (inherited || (n.LocalName == "use" && a.QualifiedName is "href" or "xlink:href" or "x" or "y"))
                {
                    sb.Append(' ').Append(a.QualifiedName).Append("=\"");
                    Escape(sb, a.Value, true);
                    sb.Append('"');
                }
            }
        }

        sb.Append('>');
    }

    // SVG 2 §13.2: a paint may give a colour after its url(), for when the reference does not work; it goes out as a plain colour too.
    private static string WithReadableFallback(string paint, bool dark)
    {
        if (!paint.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            return paint;
        }

        int end = 4;
        for (char quote = '\0'; end < paint.Length && (quote != '\0' || paint[end] != ')'); end++)
        {
            char c = paint[end];
            if (c == '\\')
            {
                end++;
            }
            else if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
        }

        if (end >= paint.Length - 1 || !CssColor.TryParse(CssTree.ParseComponentValueList(paint[(end + 1)..].Trim()).Values, out CssColor color, dark ? DarkOptions : ColorParseOptions.Default)
            || color.IsCurrentColor)
        {
            return paint;
        }

        return paint[..(end + 1)] + " " + Rgb(ToColorValue(in color, dark));
    }

    // The declarations of a style attribute without the named ones (parentheses and quotes hide a ';'); what is written in their place carries them.
    private static string WithoutDeclarations(string style, List<string> properties)
    {
        var sb = new StringBuilder(style.Length);
        int start = 0, depth = 0;
        for (int i = 0; i <= style.Length; i++)
        {
            char c = i < style.Length ? style[i] : ';';
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')' && depth > 0)
            {
                depth--;
            }
            else if (c == ';' && depth == 0)
            {
                ReadOnlySpan<char> d = style.AsSpan(start, i - start);
                int colon = d.IndexOf(':');
                if (d.Trim().Length > 0 && !(colon > 0 && Names(properties, d[..colon].Trim())))
                {
                    sb.Append(sb.Length > 0 ? ";" : string.Empty).Append(d);
                }

                start = i + 1;
            }
        }

        return sb.ToString();
    }

    private static bool Names(List<string> properties, ReadOnlySpan<char> name)
    {
        foreach (string property in properties)
        {
            if (name.Equals(property, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOverridden(List<(string Name, string Value)> geometry, string name)
    {
        foreach ((string n, _) in geometry)
        {
            if (string.Equals(n, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The geometry properties declared for a shape (SVG 2 §10.4, which elements each applies to), as attribute values.
    // auto and values the renderer cannot read as a length are left to the attribute.
    // An animated attribute is the property's presentational hint as well, so what the hint declared before the animation is not used.
    private static List<(string Name, string Value)>? CssGeometry(ComputedStyle style, string tag, Dictionary<string, string>? animatedAttributes)
    {
        List<(string, string)>? found = null;
        for (int i = 0; i < GeometryProperties.Length; i++)
        {
            string name = GeometryProperties[i];
            if (!GeometryApplies(name, tag) || !style.IsDeclared(GeometryIds[i]) || style.GetValue(GeometryIds[i]) is not { IsInitial: false } v)
            {
                continue;
            }

            if (animatedAttributes is not null && animatedAttributes.ContainsKey(name) && v.Source is { Kind: DeclarationKind.PresentationalHint })
            {
                continue;
            }

            string text = v.Text.Trim();
            if (name == "d")
            {
                // SVG 2 section 9.3.1: a style rule's path replaces the attribute's.
                if (PathAttribute(text) is { } data)
                {
                    (found ??= []).Add((name, data));
                }

                continue;
            }

            // SVG 2 section 7.8: the size of an image set to auto, or to a keyword that sizes it by its contents, is the picture's own,
            // whatever its attribute says.
            if (tag == "image" && name is "width" or "height" && (text.ToLowerInvariantAscii() is "auto" or "min-content" or "max-content" or "fit-content"))
            {
                (found ??= []).Add((name, "auto"));
                continue;
            }

            if (text.Length == 0 || text.Equals("auto", StringComparison.OrdinalIgnoreCase) || text.Contains('(', StringComparison.Ordinal))
            {
                continue;
            }

            (found ??= []).Add((name, text));
        }

        return found;
    }

    // SVG 2 section 7.8: an image's width or height that is auto is the picture's natural one, density corrected as an img's is (HTML,
    // "preferred density-corrected dimensions"). The renderer of the markup only knows the pixels of the file, so the size is written out.
    private static List<(string Name, string Value)>? WithPictureSize(Node image, List<(string Name, string Value)>? geometry, Func<Node, (double Width, double Height, double Ratio)?> pictureSize)
    {
        string? width = Declared("width"), height = Declared("height");
        bool autoWidth = IsAuto(width), autoHeight = IsAuto(height);
        if ((!autoWidth && !autoHeight) || pictureSize(image) is not { } natural)
        {
            return geometry;
        }

        // CSS Images 3 section 5.2, the default sizing algorithm, with the default object size of 300 by 150.
        bool sized = natural.Width > 0 && natural.Height > 0;
        double ratio = sized ? natural.Width / natural.Height : natural.Ratio;
        double w = 300, h = 150;
        if (!autoWidth)
        {
            if (!TryPx(width!.Trim(), out w))
            {
                return geometry;
            }

            h = ratio > 0 ? w / ratio : sized ? natural.Height : 150;
        }
        else if (!autoHeight)
        {
            if (!TryPx(height!.Trim(), out h))
            {
                return geometry;
            }

            w = ratio > 0 ? h * ratio : 300;
        }
        else if (sized)
        {
            (w, h) = (natural.Width, natural.Height);
        }
        else if (ratio > 0)
        {
            (w, h) = ratio >= 2 ? (300d, 300 / ratio) : (150 * ratio, 150d);
        }

        geometry ??= [];
        geometry.RemoveAll(static g => g.Name is "width" or "height");
        geometry.Add(("width", w.ToString(CultureInfo.InvariantCulture)));
        geometry.Add(("height", h.ToString(CultureInfo.InvariantCulture)));
        // The natural ratio may differ from the pixels' (the resolutions of the two axes may), and the picture fills its natural box.
        if (!image.HasAttribute("preserveAspectRatio"))
        {
            geometry.Add(("preserveAspectRatio", "none"));
        }

        return geometry;

        string? Declared(string name)
        {
            if (geometry is not null)
            {
                foreach ((string n, string value) in geometry)
                {
                    if (n == name)
                    {
                        return value;
                    }
                }
            }

            return image.GetAttribute(name);
        }

        static bool IsAuto(string? value) => value is null || value.AsSpan().Trim().Equals("auto", StringComparison.OrdinalIgnoreCase);
    }

    private static List<(string Name, string Value)>? WithAnimatedGeometry(List<(string Name, string Value)>? declared, Dictionary<string, string> animated, string tag)
    {
        foreach (string name in GeometryProperties)
        {
            if (animated.TryGetValue(name, out string? value) && value.Length > 0 && GeometryApplies(name, tag))
            {
                declared ??= [];
                declared.RemoveAll(d => d.Name == name);
                declared.Add((name, name == "d" ? PathAttribute(value) ?? value : value));
            }
        }

        return declared;
    }

    private static bool GeometryApplies(string name, string tag) => name switch
    {
        "x" or "y" => tag is "rect" or "image" or "foreignObject" or "svg" or "use",
        // The size of a nested svg, and of what a use shows, comes from attributes alone, as browsers have it.
        "width" or "height" => tag is "rect" or "image" or "foreignObject",
        "rx" or "ry" => tag is "rect" or "ellipse",
        "cx" or "cy" => tag is "circle" or "ellipse",
        "d" => tag == "path",
        _ => tag == "circle", // r
    };

    // The path data a d value draws: what path() holds, or nothing for none. Null for a value that is not one of these.
    internal static string? PathAttribute(string value)
    {
        value = value.Trim();
        if (value.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return value.StartsWith("path(", StringComparison.OrdinalIgnoreCase) && value.EndsWith(')') ? value[5..^1].Trim().Trim('\"', '\'') : null;
    }

    private static readonly string[] GeometryProperties = ["x", "y", "width", "height", "rx", "ry", "cx", "cy", "r", "d"];
    private static readonly int[] GeometryIds = Array.ConvertAll(GeometryProperties, static name => PropertyIds.Get(name));

    // True when the element is transformed and the matrix or its origin is more than the attribute and two pixel values can say: a
    // transform-box other than the view box, translate, rotate or scale, or an origin or a transform that depends on a size.
    private static bool NeedsOwnTransform(Node element, ComputedStyle style, bool cssDeclared, string? cssMatrix, bool unsized)
    {
        bool individual = style.IsDeclared(TranslateId) || style.IsDeclared(RotateId) || style.IsDeclared(ScaleId);
        if (!individual && (cssDeclared ? cssMatrix is null : !element.HasAttribute("transform")))
        {
            return false;
        }

        if (individual || element.HasAttribute("transform-origin")
            || (style.IsDeclared(TransformBoxId) && style.GetValue(TransformBoxId) is { IsInitial: false } box && !box.Text.Trim().Equals("view-box", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // A three-dimensional function needs the full matrix before it is flattened. Percentages of a viewport only layout knows stay
        // with the plain matrix, which is completed when it is painted.
        if (cssDeclared && style.GetValue(TransformId) is { } t && ((!unsized && t.Text.Contains('%', StringComparison.Ordinal)) || t.Text.Contains('(', StringComparison.Ordinal) && t.Text.Contains("calc", StringComparison.OrdinalIgnoreCase)
            || t.Text.Contains("3d(", StringComparison.OrdinalIgnoreCase) || t.Text.Contains("perspective(", StringComparison.OrdinalIgnoreCase) || t.Text.Contains("translateZ(", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!style.IsDeclared(TransformOriginId) || style.GetValue(TransformOriginId) is not { IsInitial: false } o)
        {
            return false;
        }

        string[] parts = o.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length != 2 || !IsPixels(parts[0]) || !IsPixels(parts[1]);

        static bool IsPixels(string s) => !s.EndsWith('%') && TryPx(s, out _);
    }

    // CSS Transforms 1: the transform property as an SVG matrix. The origin is 0 0 unless transform-origin gives two lengths in px (SVG elements
    // have no CSS box, so the reference box is the view box and its origin is the user space origin). null with true means transform: none.
    private static string? PaintServerTransform(string element) => element switch
    {
        "linearGradient" or "radialGradient" => "gradientTransform",
        "pattern" => "patternTransform",
        _ => null,
    };

    private static bool CssTransform(ComputedStyle style, string? attribute, double refW, double refH, out string? matrix, out bool originApplied)
    {
        matrix = null;
        originApplied = false;
        if (!style.IsDeclared(TransformId) || style.GetValue(TransformId) is not { IsInitial: false } v)
        {
            return false;
        }

        string text = v.Text.Trim();
        // The attribute reaches the cascade as a presentation hint; one that does not follow the grammar declares nothing.
        if (attribute is not null && !SvgTransformSyntax.IsValid(attribute) && SvgTransformSyntax.SameNumbers(text, attribute))
        {
            return false;
        }

        if (text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        matrix = Matrix(AboutOrigin(style, text, refW, refH, out originApplied));
        return true;
    }

    private static Interaction.SvgHitScene.M AboutOrigin(ComputedStyle style, string text, double refW, double refH, out bool originApplied)
    {
        originApplied = false;
        Interaction.SvgHitScene.M m = Interaction.SvgHitScene.ParseTransform(text, refW, refH);
        if (style.IsDeclared(TransformOriginId) && style.GetValue(TransformOriginId) is { IsInitial: false } o)
        {
            (string across, string down) = OriginAxes(o.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (TryOrigin(across, refW, out double ox) && TryOrigin(down, refH, out double oy))
            {
                m = Interaction.SvgHitScene.M.Translate(ox, oy).Then(m).Then(Interaction.SvgHitScene.M.Translate(-ox, -oy));
                originApplied = true;
            }
        }

        return m;
    }

    private static string Matrix(in Interaction.SvgHitScene.M m) =>
        string.Create(CultureInfo.InvariantCulture, $"matrix({m.A + 0.0:R} {m.B + 0.0:R} {m.C + 0.0:R} {m.D + 0.0:R} {m.E + 0.0:R} {m.F + 0.0:R})");

    // Percentages only move a transform, and in proportion to the box: the matrix at no size and what a unit of width and of height add to
    // its translation give the matrix at any size. Null when the size changes nothing.
    private static SvgPercentTransform? PercentTerms(ComputedStyle style, int offset)
    {
        string text = style.GetValue(TransformId) is { IsInitial: false } v ? v.Text.Trim() : "";
        if (!text.Contains('%'))
        {
            return null;
        }

        Interaction.SvgHitScene.M m = AboutOrigin(style, text, 0, 0, out _), w = AboutOrigin(style, text, 1, 0, out _), h = AboutOrigin(style, text, 0, 1, out _);
        return new SvgPercentTransform(offset, m, w.E - m.E, h.E - m.E, w.F - m.F, h.F - m.F);
    }

    private static string Finish(StringBuilder sb, List<SvgPercentTransform>? percent, int from)
    {
        string markup = sb.ToString();
        if (percent is not null)
        {
            SvgPercentTransforms.CountElements(markup, percent, from);
        }

        return markup;
    }

    // The reference box of percentages in a CSS transform on an SVG element without a CSS box: the nearest viewport's view box
    // (CSS Transforms 1 §2, transform-box: view-box), here that of the outermost svg, else its width and height: the CSS ones where they are lengths in px, then the attributes.
    internal static void TransformReference(Node root, ComputedStyle? style, out double w, out double h)
    {
        w = h = 0;
        string? vb = root.GetAttribute("viewBox");
        if (vb is not null)
        {
            string[] p = vb.Split([' ', ',', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 4 && TryPx(p[2], out double vw) && TryPx(p[3], out double vh))
            {
                w = vw;
                h = vh;
                return;
            }
        }

        w = Extent("width");
        h = Extent("height");

        double Extent(string name)
        {
            if (style is not null && style.IsDeclared(name) && style.GetValue(name) is { IsInitial: false } css && TryPx(css.Text.Trim(), out double fromStyle))
            {
                return fromStyle;
            }

            return root.GetAttribute(name) is { } a && TryPx(a, out double fromAttribute) ? fromAttribute : 0;
        }
    }

    // CSS Transforms 1 §8: a lone value leaves the other axis at the center, and two keywords may come in either order.
    private static (string X, string Y) OriginAxes(string[] parts)
    {
        if (parts.Length == 0)
        {
            return (string.Empty, string.Empty);
        }

        string first = parts[0], second = parts.Length > 1 ? parts[1] : "center";
        return Is(first, "top") || Is(first, "bottom") || Is(second, "left") || Is(second, "right") ? (second, first) : (first, second);

        static bool Is(string s, string keyword) => s.Equals(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryOrigin(string s, double reference, out double v)
    {
        double? fraction = s.Equals("left", StringComparison.OrdinalIgnoreCase) || s.Equals("top", StringComparison.OrdinalIgnoreCase) ? 0
            : s.Equals("center", StringComparison.OrdinalIgnoreCase) ? 0.5
            : s.Equals("right", StringComparison.OrdinalIgnoreCase) || s.Equals("bottom", StringComparison.OrdinalIgnoreCase) ? 1
            : null;
        if (fraction is { } f)
        {
            v = f * reference;
            return true;
        }

        if (s.EndsWith('%'))
        {
            bool ok = double.TryParse(s.AsSpan(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
            v = v * reference / 100;
            return ok;
        }

        return TryPx(s, out v);
    }

    private static bool TryPx(string s, out double v)
    {
        v = 0;
        if (s.EndsWith("px", StringComparison.Ordinal))
        {
            s = s.Substring(0, s.Length - 2);
        }

        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    // The value of one declaration in a style attribute (the last one wins), or null; parentheses and quotes hide a ';'.
    internal static string? StyleDeclarationValue(string? style, string property)
    {
        if (style is null || style.Length > 4096)
        {
            return null;
        }

        string? found = null;
        int start = 0, depth = 0;
        for (int i = 0; i <= style.Length; i++)
        {
            char c = i < style.Length ? style[i] : ';';
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')' && depth > 0)
            {
                depth--;
            }
            else if (c == ';' && depth == 0)
            {
                ReadOnlySpan<char> d = style.AsSpan(start, i - start);
                int colon = d.IndexOf(':');
                if (colon > 0 && d[..colon].Trim().Equals(property, StringComparison.OrdinalIgnoreCase))
                {
                    found = d[(colon + 1)..].Trim().ToString();
                }

                start = i + 1;
            }
        }

        return found;
    }

    // The properties the SVG renderer reads from a style attribute (SVG 2 section 6.4, presentation attributes). Names OneHtml's
    // property table does not know simply read as null and are skipped.
    internal static readonly string[] CascadedProperties =
    [
        "clip-path", "clip-rule", "color", "cursor", "mask-type", "color-interpolation", "color-rendering", "direction", "display", "dominant-baseline", "fill", "fill-opacity",
        "fill-rule", "filter", "flood-color", "flood-opacity", "font-family", "font-size", "font-size-adjust", "font-stretch", "font-style", "font-variant", "font-weight",
        "image-rendering", "isolation", "letter-spacing", "lighting-color", "marker-end", "marker-mid", "marker-start", "mask", "mix-blend-mode", "opacity", "paint-order",
        "pointer-events", "shape-rendering", "stop-color", "stop-opacity", "stroke", "stroke-dasharray", "stroke-dashoffset", "stroke-linecap",
        "stroke-linejoin", "stroke-miterlimit", "stroke-opacity", "stroke-width", "text-anchor", "text-decoration", "text-rendering", "text-shadow",
        "vector-effect", "visibility", "word-spacing", "writing-mode",
    ];

    // Property ids of the names above and of those asked about for every element, so none is looked up by name each time.
    private static readonly int[] CascadedIds = Array.ConvertAll(CascadedProperties, static name => PropertyIds.Get(name));

    // By property id: one more than the index in CascadedProperties, or zero.
    private static readonly byte[] CascadedIndex = IndexCascaded();

    private static readonly int ClipPathId = PropertyIds.Get("clip-path"), DisplayId = PropertyIds.Get("display"), MaskId = PropertyIds.Get("mask"),
        MaskImageId = PropertyIds.Get("mask-image"), OffsetId = PropertyIds.Get("offset"), OffsetPathId = PropertyIds.Get("offset-path"),
        PerspectiveId = PropertyIds.Get("perspective"), RotateId = PropertyIds.Get("rotate"), ScaleId = PropertyIds.Get("scale"),
        TransformId = PropertyIds.Get("transform"), TransformBoxId = PropertyIds.Get("transform-box"),
        TransformOriginId = PropertyIds.Get("transform-origin"), TranslateId = PropertyIds.Get("translate");

    private static readonly int OutlineColorId = PropertyIds.Get("outline-color"), OutlineOffsetId = PropertyIds.Get("outline-offset"),
        OutlineStyleId = PropertyIds.Get("outline-style"), OutlineWidthId = PropertyIds.Get("outline-width");

    private static byte[] IndexCascaded()
    {
        var index = new byte[PropertyIds.Count];
        for (int i = 0; i < CascadedIds.Length; i++)
        {
            if (CascadedIds[i] >= 0)
            {
                index[CascadedIds[i]] = (byte)(i + 1);
            }
        }

        return index;
    }

    // Bit i: the cascade decided CascadedProperties[i]. An element declares a few properties, so this walks those rather than the whole list.
    private static ulong DeclaredCascaded(ComputedStyle style)
    {
        ulong declared = 0;
        foreach (int id in style.DeclaredIds)
        {
            if (CascadedIndex[id] is > 0 and var index)
            {
                declared |= 1UL << (index - 1);
            }
        }

        return declared;
    }

    private static readonly List<string> BoxBackground = ["background", "background-color"];

    // What the painter does to the box of an outermost svg as a whole. None of them is inherited.
    private static readonly string[] BoxEffects = ["clip-path", "filter", "isolation", "mask", "mix-blend-mode", "opacity"];

    // The cascaded properties above that are not inherited.
    private static readonly string[] NotInherited =
    [
        "clip-path", "mask-type", "display", "filter", "flood-color", "flood-opacity", "isolation", "lighting-color", "mask", "mix-blend-mode", "opacity", "stop-color",
        "stop-opacity", "text-decoration", "vector-effect",
    ];

    // SVG 2 section 6.1 and CSS Cascade 4: author rules and the style attribute beat presentation attributes, which beat inheritance.
    // The renderer applies the attributes and inheritance itself, so only what the page's cascade declared for this element goes out
    // as a style attribute (written before the element's own style attribute, which therefore still wins ties). The outermost svg
    // also takes what its HTML ancestors pass down (fill, color, font-*), unless it has the attribute of that name; for deeper
    // elements the parent's declared values reach them through the renderer's own inheritance.
    private static bool AppendCascadedStyle(StringBuilder sb, ComputedStyle style, Node element, bool isRoot, ColorValue rootColor, bool dark, string? clipOverride = null, string? trailer = null, bool dropOwnTransform = false, bool dropOwnOrigin = false, bool inheritedOnly = false, SvgLengthEnv? lengths = null, ComputedStyle? visited = null, bool boxed = false, Dictionary<string, string>? animated = null, bool dropMask = false)
    {
        // The properties the cascade has decided. The element's own style text follows what is written here and would overrule it,
        // with a colour syntax or a var() the renderer cannot read, or with a declaration the cascade had dropped.
        List<string>? decided = null;
        bool open = false;
        bool colorWritten = false;
        ulong declared = DeclaredCascaded(style);
        // Below the outermost svg, with nothing dropped, visited or animated, only what the cascade decided can go out: the walk is over
        // those alone, in the order of the list.
        ulong walked = !isRoot && !boxed && !dropMask && visited is null && animated is null ? declared : ulong.MaxValue >> (64 - CascadedProperties.Length);
        for (; walked != 0; walked &= walked - 1)
        {
            int i = BitOperations.TrailingZeroCount(walked);
            string name = CascadedProperties[i];
            if ((boxed && Array.IndexOf(BoxEffects, name) >= 0) || (dropMask && name == "mask"))
            {
                (decided ??= []).Add(name); // and out of the element's own style text
                continue;
            }

            if (inheritedOnly && Array.IndexOf(NotInherited, name) >= 0)
            {
                continue;
            }

            if (animated is not null && animated.TryGetValue(name, out string? running))
            {
                sb.Append(open ? ";" : " style=\"").Append(name).Append(':');
                open = true;
                Escape(sb, name == "clip-path" && clipOverride is not null ? clipOverride : running, true);
                (decided ??= []).Add(name);
                colorWritten |= name == "color";
                continue;
            }

            // color too: it is what currentColor means to the drawing.
            if (visited is not null && name is "fill" or "stroke" or "color" && VisitedPaint(name, style, visited, isRoot && !element.HasAttribute(name), dark) is { } visitedText)
            {
                sb.Append(open ? ";" : " style=\"").Append(name).Append(':');
                open = true;
                Escape(sb, visitedText, true);
                (decided ??= []).Add(name);
                colorWritten |= name == "color";
                continue;
            }

            // What the cascade did not decide for the element goes out only on the outermost svg, which also takes what it inherits.
            if ((declared & (1UL << i)) == 0 && (!isRoot || element.HasAttribute(name)))
            {
                continue;
            }

            StyleValue? v = style.GetValue(CascadedIds[i]);
            if (v is null || v.IsInitial || v.Source is not { } src || src.Origin == StyleOrigin.UserAgent)
            {
                continue;
            }

            (decided ??= []).Add(name);

            // CSS Color 4 §4 and §14: a colour goes out as its computed value, because the renderer reads only plain colour syntax
            // (not oklch(), color-mix(), light-dark() and the rest). currentcolor stays a keyword and follows the written `color`.
            string text;
            if (isRoot && name == "color")
            {
                text = Rgb(rootColor);
            }
            else if (IsColorProperty(name) && CssColor.TryParse(v.Tokens, out CssColor parsed, dark ? DarkOptions : ColorParseOptions.Default))
            {
                if (parsed.IsCurrentColor)
                {
                    if (name == "color")
                    {
                        continue; // currentcolor on color itself means the inherited colour
                    }

                    text = "currentColor";
                }
                else
                {
                    // CSS Color 5: a color-mix() or relative color of currentcolor is computed with the element's own color.
                    if (parsed.DependsOnCurrentColor && name != "color")
                    {
                        parsed = parsed.Resolve(style.Color);
                    }

                    text = Rgb(ToColorValue(in parsed, dark));
                }
            }
            else if (clipOverride is not null && name == "clip-path")
            {
                text = clipOverride;
            }
            else
            {
                text = name is "fill" or "stroke" ? WithReadableFallback(v.Text, dark) : v.Text;
                if (lengths is not null && IsLengthProperty(name))
                {
                    // The renderer reads plain lengths only: a calculation or a font-relative unit goes out as user units (CSS Values 4 section 6).
                    string? plain = lengths.Lower(text, name == "font-size" ? style.Parent?.FontSizePx ?? lengths.FontSize : style.FontSizePx);
                    if (plain is not null)
                    {
                        text = plain;
                    }
                }
            }

            if (text.Length == 0)
            {
                continue;
            }

            if (name is "fill-opacity" or "stroke-opacity")
            {
                text = InAlphaSteps(text);
            }

            sb.Append(open ? ";" : " style=\"").Append(name).Append(':');
            open = true;
            Escape(sb, text, true);
            if (src.IsImportant)
            {
                sb.Append(" !important");
            }
        }

        if (isRoot && !colorWritten && !element.HasAttribute("color") && !rootColor.IsCurrentColor)
        {
            // The renderer's own default is black; the page's used colour (white text under a dark scheme, say) is what currentColor means.
            sb.Append(open ? ";" : " style=\"").Append("color:").Append(Rgb(rootColor));
            open = true;
        }

        if (clipOverride is not null && !open)
        {
            // The shape came from the element's own style attribute, which is written after this, so the override goes last.
            sb.Append(" style=\"clip-path:").Append(clipOverride);
            open = true;
        }

        if (!open && trailer is null)
        {
            return false;
        }

        if (!open)
        {
            sb.Append(" style=\"");
        }

        if (!inheritedOnly && element.GetAttribute("style") is { Length: > 0 } own)
        {
            sb.Append(open ? ";" : string.Empty);
            string ownText = dropOwnTransform ? WithoutDeclarations(own, ["transform"]) : own;
            if (boxed)
            {
                ownText = WithoutDeclarations(ownText, BoxBackground);
            }

            if (decided is not null)
            {
                ownText = WithoutDeclarations(ownText, decided);
            }

            Escape(sb, dropOwnOrigin ? WithoutDeclarations(ownText, ["transform-origin", "transform-box"]) : ownText, true);
            open = true;
            if (clipOverride is not null)
            {
                sb.Append(";clip-path:").Append(clipOverride);
            }
        }

        if (trailer is not null)
        {
            sb.Append(open ? ";" : string.Empty).Append(trailer);
        }

        sb.Append('"');
        return true;
    }

    // The outline of an element that declares one, for the rasterizer to draw around its box (CSS UI 4 section 3): how far the middle of the
    // line lies outside the box, its width and its colour. Every style but none and hidden is drawn solid.
    private static void AppendOutline(StringBuilder sb, ComputedStyle style, bool dark, SvgLengthEnv? lengths)
    {
        if (!style.IsDeclared(OutlineStyleId) || style.GetValue(OutlineStyleId) is not { IsInitial: false } kind
            || kind.Text.Trim() is "none" or "hidden" or "initial" or "unset" or "revert")
        {
            return;
        }

        double width = Px(OutlineWidthId, 3), offset = Px(OutlineOffsetId, 0);
        if (!(width > 0))
        {
            return;
        }

        CssColor own = style.Color;
        ColorValue color = ToColorValue(in own, dark);
        if (style.IsDeclared(OutlineColorId) && style.GetValue(OutlineColorId) is { IsInitial: false } paint
            && CssColor.TryParse(paint.Tokens, out CssColor parsed, dark ? DarkOptions : ColorParseOptions.Default) && !parsed.IsCurrentColor)
        {
            color = ToColorValue(parsed.DependsOnCurrentColor ? parsed.Resolve(style.Color) : parsed, dark);
        }

        sb.Append(" data-onerender-outline=\"").Append(CultureInfo.InvariantCulture, $"{offset + (width / 2)} {width} {Rgb(color)}").Append('"');

        double Px(int id, double initial)
        {
            if (!style.IsDeclared(id) || style.GetValue(id) is not { IsInitial: false } v)
            {
                return initial;
            }

            string text = v.Text.Trim();
            return text switch
            {
                "thin" => 1,
                "medium" => 3,
                "thick" => 5,
                _ => TryPx(lengths?.Lower(text, style.FontSizePx) ?? text, out double px) && double.IsFinite(px) ? px : initial,
            };
        }
    }

    // Selectors 4 §8.3 and CSS Color 4: a :visited rule may change a paint only from one color to another, and the alpha stays the unvisited one so
    // the page cannot tell which pixels are translucent. A paint that is none, a url() or currentcolor in either style is left alone.
    private static string? VisitedPaint(string name, ComputedStyle unvisited, ComputedStyle visited, bool inheritedAtRoot, bool dark)
    {
        StyleValue? vv = visited.GetValue(name);
        if (vv is null || vv.IsInitial || vv.Source is not { } src || src.Origin == StyleOrigin.UserAgent || !(visited.IsDeclared(name) || inheritedAtRoot)
            || !CssColor.TryParse(vv.Tokens, out CssColor vc, dark ? DarkOptions : ColorParseOptions.Default) || vc.IsCurrentColor)
        {
            return null;
        }

        float alpha = 1;
        StyleValue? uv = unvisited.GetValue(name);
        if (uv is { IsInitial: false } && (unvisited.IsDeclared(name) || inheritedAtRoot))
        {
            if (!CssColor.TryParse(uv.Tokens, out CssColor uc, dark ? DarkOptions : ColorParseOptions.Default) || uc.IsCurrentColor)
            {
                return null;
            }

            alpha = ToColorValue(in uc, dark).A;
        }
        else if (name == "stroke")
        {
            return null; // unvisited stroke is none
        }

        ColorValue c = ToColorValue(in vc, dark);
        return Rgb(new ColorValue(c.R, c.G, c.B, alpha));
    }

    // A presentation attribute is parsed as a declaration of its property (SVG 2 section 6.1), so var() in it reads the element's custom
    // properties. The renderer knows nothing of the page's custom properties, so the substituted text is what goes out. What var() leaves is
    // CSS: a geometry property takes no number without a unit other than 0, except in a quirks mode document (CSS Values 4 section 6).
    private static string SubstituteVar(string value, string name, ComputedStyle style, Node element)
    {
        if (value.Length > 512 || !value.Contains("var(", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        SubstitutionResult result = VarSubstitution.Substitute(CssTree.ParseComponentValueList(value).Values, style.CustomProperties);
        if (result.Status != SubstitutionStatus.Ok || result.Text is not { } substituted)
        {
            return value;
        }

        string text = substituted.Trim();
        return name is "x" or "y" or "cx" or "cy" or "r" or "rx" or "ry" or "width" or "height" && element.Document!.Mode != QuirksMode.Quirks
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && number != 0
            ? value
            : text;
    }

    private static bool IsLengthProperty(string name) => name is "font-size" or "stroke-width" or "stroke-dasharray" or "stroke-dashoffset" or "letter-spacing" or "word-spacing";

    // The attributes of SVG 2 section 11 and 13 that hold lengths; width and height of the outermost svg are read as its size elsewhere.
    private static bool IsLengthAttribute(string name, bool isRoot) =>
        name is "x" or "y" or "cx" or "cy" or "r" or "rx" or "ry" or "x1" or "x2" or "y1" or "y2" or "dx" or "dy" or "stroke-width" or "stroke-dasharray"
            or "stroke-dashoffset" or "font-size" or "letter-spacing" or "word-spacing" || (!isRoot && name is "width" or "height");

    internal static readonly ColorParseOptions DarkOptions = new() { DarkScheme = true };

    private static bool IsColorProperty(string name) =>
        name is "color" or "fill" or "stroke" or "stop-color" or "flood-color" or "lighting-color";

    // A parsed colour as sRGB; system colours take their value under the used scheme (CSS Color Adjust 1 §2.2).
    internal static ColorValue ToColorValue(in CssColor c, bool dark)
    {
        if (c.SystemName is { } system && SystemColors.TryResolve(system, dark, out ColorValue resolved))
        {
            return resolved;
        }

        (double r, double g, double b, double a) = c.ToSrgb();
        return new ColorValue((float)r, (float)g, (float)b, (float)a);
    }

    // rgb()/rgba() with the alpha kept to three places: the plainest syntax the renderer reads. Out-of-gamut channels clamp (CSS Color 4 §13.2).
    // The renderer holds a colour's alpha in 8 bits and multiplies it by fill-opacity or stroke-opacity (SVG 2 section 13.2). The
    // opacity goes out in the same steps, so that half-transparent paint draws the same pixels however it was spelled.
    private static string InAlphaSteps(string opacity)
    {
        ReadOnlySpan<char> number = opacity.AsSpan().Trim();
        double whole = 1;
        if (number.EndsWith("%"))
        {
            number = number[..^1];
            whole = 100;
        }

        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value / whole is > 0 and < 1
            ? (Math.Round(value / whole * 255, MidpointRounding.AwayFromZero) / 255).ToString("R", CultureInfo.InvariantCulture)
            : opacity;
    }

    internal static string Rgb(ColorValue c)
    {
        static int Ch(float v) => (int)Math.Round(Math.Clamp(v, 0f, 1f) * 255, MidpointRounding.AwayFromZero);
        string rgb = Ch(c.R).ToString(CultureInfo.InvariantCulture) + ", " + Ch(c.G).ToString(CultureInfo.InvariantCulture) + ", " + Ch(c.B).ToString(CultureInfo.InvariantCulture);
        if (c.A >= 1)
        {
            return "rgb(" + rgb + ")";
        }

        return "rgba(" + rgb + ", " + Math.Round(Math.Clamp(c.A, 0f, 1f), 3).ToString("0.###", CultureInfo.InvariantCulture) + ")";
    }

    internal static void Escape(StringBuilder sb, ReadOnlySpan<char> text, bool attribute)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"' when attribute: sb.Append("&quot;"); break;
                case < ' ' when c is not ('\t' or '\n' or '\r'): break; // not valid in XML 1.0
                default: sb.Append(c); break;
            }
        }
    }

    /// <summary>SVG 2 §8.2 and HTML §15.4: the natural width and height of the root from its attributes, and the ratio of its viewBox.</summary>
    public static void ReadSize(Node root, out double width, out double height, out double ratio)
    {
        width = height = double.NaN;
        ratio = 0;
        Span<double> nums = stackalloc double[4];
        foreach (Attr a in root.Attributes)
        {
            string name = a.LocalName;
            if (name == "width")
            {
                width = Length(a.Value);
            }
            else if (name == "height")
            {
                height = Length(a.Value);
            }
            else if (name == "viewBox")
            {
                ReadOnlySpan<char> v = a.Value;
                int count = 0, i = 0;
                while (i < v.Length && count < 4)
                {
                    while (i < v.Length && (v[i] is ' ' or ',' or '\t' or '\n' or '\r'))
                    {
                        i++;
                    }

                    int s = i;
                    while (i < v.Length && !(v[i] is ' ' or ',' or '\t' or '\n' or '\r'))
                    {
                        i++;
                    }

                    if (i > s && double.TryParse(v[s..i], NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    {
                        nums[count++] = d;
                    }
                    else if (i > s)
                    {
                        break;
                    }
                }

                if (count == 4 && nums[2] > 0 && nums[3] > 0)
                {
                    ratio = nums[2] / nums[3];
                }
            }
        }

        // With one dimension and a viewBox the other follows the ratio; with neither there is no natural size (the 300 × 150 default applies).
        if (ratio > 0 && !double.IsNaN(width) && double.IsNaN(height))
        {
            height = width / ratio;
        }
        else if (ratio > 0 && double.IsNaN(width) && !double.IsNaN(height))
        {
            width = height * ratio;
        }
    }

    // A plain number or px length; percentages and other units give no natural size.
    private static double Length(ReadOnlySpan<char> s)
    {
        s = s.Trim();
        if (s.EndsWith("px", StringComparison.Ordinal))
        {
            s = s[..^2];
        }

        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) && d >= 0 ? d : double.NaN;
    }
}
