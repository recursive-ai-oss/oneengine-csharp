using System;
using System.Globalization;
using System.Text;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The user-agent sheets, parsed once: the CSS of the HTML Standard's Rendering section (see <c>docs/cascade.md</c>).</summary>
internal static class UserAgentSheets
{
    private static readonly Lazy<Stylesheet> StandardSheet = new(() => Stylesheet.Parse(UserAgentStylesheetData.Standard.Replace(FormInTable, string.Empty, StringComparison.Ordinal) + "dialog::backdrop { position: fixed; inset: 0; }" + ChromeDifferences + FormControlDefaults + SvgDefaults + PseudoElementDefaults + ForcedColorsDefaults + FullscreenRules + ViewTransitionRules, "about:user-agent", null, default), LazyThreadSafetyMode.ExecutionAndPublication);
    // HTML Rendering "Tables": this rule is for HTML documents only, so it is taken out of the shared sheet (XHTML shows such a form).
    private const string FormInTable = ":is(table, thead, tbody, tfoot, tr) > form { display: none !important; }";
    private static readonly Lazy<Stylesheet> HtmlDocumentSheet = new(() => Stylesheet.Parse("@namespace \"http://www.w3.org/1999/xhtml\";\n" + FormInTable, "about:user-agent", null, default), LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<Stylesheet> MathSheet = new(() => Stylesheet.Parse(MathMlRules, "about:user-agent", null, default), LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<Stylesheet> QuirksSheet = new(() => Stylesheet.Parse(UserAgentStylesheetData.Quirks, "about:user-agent-quirks", null, default), LazyThreadSafetyMode.ExecutionAndPublication);

    // What Chrome's computed style of a form control shows beyond the HTML Standard's rendering section (black-box, Chrome for Testing 156 on Linux with light colours):
    // the platform control font (Arial at 13.3333px there; `font: -webkit-small-control` names it), the field and button boxes (borders, padding, backgrounds), the
    // cursor, and the dimmed disabled colours. The section's rules still apply first; these come after and win only where they have at least the same specificity.
    // The corner radii are written as longhands because the library keeps a `border-radius` shorthand under its own name.
    // They are user-agent rules, so any author declaration overrides them, and a control inside a shadow tree gets them like any other (`font: inherit` is how a component asks for its own font).
    // Colours are the light scheme's; `color-scheme: dark` does not change them.
    // Where Chrome's computed style differs from the HTML Standard's rendering section (black-box, Chrome for Testing 156): a list item inherits
    // text-align like any element; the section's `match-parent` is not applied.
    private const string ChromeDifferences = """

        li { text-align: inherit; }

        /* Chrome maps align=absbottom on embedded content and images to the bottom of the line. */
        embed[align=absbottom i], iframe[align=absbottom i], img[align=absbottom i], input[type=image i][align=absbottom i], object[align=absbottom i] { vertical-align: bottom; }
        """;

    // MathML Core appendix A. The first rule is for every MathML element, unknown ones too; the others name theirs. math-shift is not a
    // property here: layout reads it from the structure.
    private const string MathMlRules = """
        @namespace url(http://www.w3.org/1998/Math/MathML);
        * { font-size: math; display: block math; writing-mode: horizontal-tb !important; }
        math { direction: ltr; text-indent: 0; letter-spacing: normal; line-height: normal; word-spacing: normal; font-family: math; font-size: inherit; font-style: normal; font-weight: normal; display: inline math; math-style: compact; math-depth: 0; }
        math[display="block" i] { display: block math; math-style: normal; }
        math[display="inline" i] { display: inline math; math-style: compact; }
        merror { border: 1px solid red; background-color: lightYellow; }
        mphantom { visibility: hidden; }
        mi { text-transform: math-auto; }
        mtable { display: inline-table; math-style: compact; }
        mtr { display: table-row; }
        mtd { display: table-cell; text-align: center; padding: 0.5ex 0.4em; }
        mfrac { padding-inline: 1px; }
        """;

    // CSS View Transitions 1 section 5: the document element takes part in a view transition under the name "root".
    private const string ViewTransitionRules = """

        :root { view-transition-name: root; }
        """;

    // Fullscreen Standard, rendering section (Chrome for Testing 156 has the same declarations). In this sheet, and only here, :fullscreen means an
    // element whose flag is set: Chrome styles no shadow host of one, and these declarations would otherwise take the host over too.
    private const string FullscreenRules = """

        *|*:fullscreen:not(:root) {
          position: fixed !important;
          inset: 0 !important;
          margin: 0 !important;
          box-sizing: border-box !important;
          min-width: 0px !important;
          max-width: none !important;
          min-height: 0px !important;
          max-height: none !important;
          width: 100% !important;
          height: 100% !important;
          transform: none !important;
          object-fit: contain;
        }
        iframe:fullscreen {
          border: none !important;
          padding: 0 !important;
        }
        *|*:fullscreen:not(:root)::backdrop {
          position: fixed;
          inset: 0;
          background: black;
        }
        """;

    private const string FormControlDefaults = """

        input, select, textarea, button { font: 13.3333px Arial; }
        textarea, input:is([type=date i], [type=time i], [type=datetime-local i], [type=month i], [type=week i]) { font-family: monospace; }
        label, input, select, button { cursor: default; }

        /* The text of a control is the system colour, not the colour around it; only a file input inherits. */
        input:not([type=file i]), textarea, select { color: fieldtext; }
        input:is([type=button i], [type=submit i], [type=reset i], [type=color i]), button { color: buttontext; }

        input:not(:is([type=button i], [type=submit i], [type=reset i], [type=checkbox i], [type=radio i], [type=range i], [type=color i], [type=file i], [type=image i], [type=hidden i])) {
          background-color: rgb(255, 255, 255); border: 2px inset rgb(118, 118, 118); padding: 1px 2px; overflow: clip; cursor: text;
        }
        input:is([type=date i], [type=time i], [type=datetime-local i], [type=month i], [type=week i]) { padding: 0 0 0 1px; cursor: default; }
        input:is([type=button i], [type=submit i], [type=reset i]), button { background-color: rgb(239, 239, 239); border: 2px outset rgb(0, 0, 0); padding: 1px 6px; text-align: center; }
        input:is([type=button i], [type=submit i], [type=reset i]) { white-space: pre; }
        input:is([type=button i], [type=submit i], [type=reset i], [type=color i]) { overflow: clip; }
        input[type=color i] { background-color: rgb(239, 239, 239); border: 1px solid rgb(0, 0, 0); padding: 1px 2px; }
        input[type=checkbox i] { margin: 3px 3px 3px 4px; }
        input[type=radio i] { margin: 3px 3px 0 5px; border-top-left-radius: 50%; border-top-right-radius: 50%; border-bottom-right-radius: 50%; border-bottom-left-radius: 50%; }
        input[type=range i] { background-color: rgb(255, 255, 255); color: rgb(157, 150, 142); margin: 2px; }
        input[type=file i] { overflow: clip; white-space: pre; align-items: baseline; text-overflow: ellipsis; }
        input[type=image i] { cursor: pointer; overflow: clip; overflow-clip-margin: content-box; }

        textarea { display: inline-block; background-color: rgb(255, 255, 255); border: 1px solid rgb(118, 118, 118); padding: 2px; overflow: auto; overflow-wrap: break-word; resize: both; cursor: text; }
        select { padding: 0; background-color: rgb(239, 239, 239); border: 1px solid rgb(118, 118, 118); border-top-left-radius: 0px; border-top-right-radius: 0px; border-bottom-right-radius: 0px; border-bottom-left-radius: 0px; align-items: center; overflow: clip; overflow-clip-margin: content-box; white-space: pre; }
        select[multiple], select[size]:not([size="1"], [size="0"]) { background-color: rgb(255, 255, 255); border-top-left-radius: 2px; border-top-right-radius: 2px; border-bottom-right-radius: 2px; border-bottom-left-radius: 2px; align-items: flex-start; overflow-x: hidden; overflow-y: scroll; overflow-clip-margin: 0px; white-space: normal; text-wrap-mode: nowrap; vertical-align: text-bottom; }
        /* A list box is as tall as its rows (rows x line height, 4 rows by default); a drop-down keeps its normal height. */
        select[multiple], select[size]:not([size="1"], [size="0"]) { block-size: calc(max(24px, 1lh) * attr(size type(<integer>), 4)); }
        select[multiple][size="0"] { block-size: calc(max(24px, 1lh) * 4); }
        meter, progress { display: inline-block; box-sizing: border-box; vertical-align: -0.2em; }

        button:disabled, input:is([type=button i], [type=submit i], [type=reset i], [type=color i]):disabled { color: rgba(16, 16, 16, 0.3); background-color: rgba(239, 239, 239, 0.3); border-color: rgba(118, 118, 118, 0.3); }
        input:not(:is([type=button i], [type=submit i], [type=reset i], [type=checkbox i], [type=radio i], [type=range i], [type=color i], [type=file i], [type=image i], [type=hidden i])):disabled, textarea:disabled { color: rgb(84, 84, 84); background-color: rgba(239, 239, 239, 0.3); border-color: rgba(118, 118, 118, 0.3); }
        input:is([type=checkbox i], [type=radio i], [type=file i]):disabled { color: rgb(84, 84, 84); }
        input[type=file i]:disabled, input[type=range i]:disabled { border-color: rgba(118, 118, 118, 0.3); }
        input[type=range i]:disabled { color: rgb(197, 197, 197); background-color: transparent; }
        input:disabled, textarea:disabled, select:disabled, button:disabled { cursor: default; }
        select:disabled { color: rgb(128, 128, 128); opacity: 0.7; border-color: rgba(118, 118, 118, 0.3); }

        /* None of what follows is in the rendering section; Chrome shows it. The options of a drop-down or list box, */
        option { padding: 0 2px 1px; white-space: nowrap; min-height: 1.2em; }
        optgroup option { font-weight: normal; }
        /* Its own or its group's disabledness only: the options of a disabled select match :disabled but take the select's colour. */
        option[disabled], optgroup[disabled] option { color: rgb(128, 128, 128); }
        /* the labels of button inputs (a button element's text stays selectable), */
        input:is([type=button i], [type=submit i], [type=reset i]) { user-select: none; }
        /* and replaced content, which is clipped to its content box. */
        img, video, canvas, iframe, embed, object { overflow: clip; overflow-clip-margin: content-box; }
        """;

    // CSS Color Adjust 1 section 3: under forced colors a link takes the system link colors, not the fixed blue, purple and red of the HTML Standard's
    // rendering section (which are the same system colors' light-scheme values). Kept after the rendering rules so it wins at equal specificity.
    private const string ForcedColorsDefaults = """

        @media (forced-colors: active) {
          :link { color: LinkText; }
          :visited { color: VisitedText; }
          :link:active, :visited:active { color: ActiveText; }
        }
        """;

    // The default style sheet of SVG 2: the elements that establish a viewport clip to it, unless the svg element is the document element. `*|` because
    // the sheet's default namespace is HTML's.
    private const string SvgDefaults = """

        *|svg:not(:root), *|symbol, *|image, *|marker, *|pattern, *|foreignObject { overflow: hidden; }
        /* A link in SVG shows the hand as an HTML one does. */
        *|a:any-link { cursor: pointer; }
        """;

    // What Chrome's computed style of ::placeholder shows (black-box): grey text, no pointer events, a block box, the line height an input sets
    // (a textarea takes the author's), and no box while a value hides the placeholder; the author cannot change the !important ones. The HTML Standard has no rule for it.
    //
    // The parts of a range slider are real elements inside Chrome's shadow tree. Its DevTools protocol reports their computed style: block boxes
    // with border-box sizing, an isolated bidi context and the initial values of every property that does not inherit (the input's border, margin,
    // padding, background and opacity do not reach them). The track also grows to fill the flex container around it, centres itself and has no
    // theme appearance. Sizes are used values from layout and are not declared here. The fill has no part in Chrome, so it has no defaults.
    // A meter's track and fill are the parts CSS Forms 1 defines for the slider-like controls; Chrome has no such parts, so the defaults are the base
    // appearance rules of that draft's user-agent stylesheet (the sizes are the block-size and inline-size it gives, not used values from layout).
    private const string PseudoElementDefaults = """

        /* CSS UI 4 section 6.3: an inert subtree stays inert, and a modal dialog is not made inert by the page around it. */
        dialog:modal { interactivity: auto; }
        [inert] { interactivity: inert !important; }

        input[placeholder]::placeholder, textarea[placeholder]::placeholder { color: #757575; display: block !important; pointer-events: none !important; }
        input[placeholder]::placeholder { line-height: normal !important; }
        input[placeholder]:not(:placeholder-shown)::placeholder, textarea[placeholder]:not(:placeholder-shown)::placeholder { display: none !important; }

        /* The parts of the color, number and search inputs, as the computed style of Chrome 156 shows them. */
        input[type=color i]::-webkit-color-swatch-wrapper { display: flex; box-sizing: border-box; width: 100%; height: 100%; padding: 4px 2px; }
        input[type=color i]::-webkit-color-swatch { display: block; flex: 1; border: 1px solid rgb(119, 119, 119); color-scheme: light only; }
        input[type=number i]::-webkit-inner-spin-button { display: block; appearance: auto; align-self: stretch; flex-shrink: 0; width: 15px; min-width: 15px; opacity: 0; pointer-events: none; cursor: default; }
        input[type=search i]::-webkit-search-cancel-button { display: block; appearance: auto; flex-shrink: 0; width: 9px; height: 9px; margin-inline: 1px 3px; opacity: 0; pointer-events: none; user-select: none !important; cursor: default; }

        input[type=range i]::slider-track { display: block; box-sizing: border-box; flex-grow: 1; flex-basis: 0%; align-self: center; appearance: none; unicode-bidi: isolate; }
        input[type=range i]::slider-thumb { display: block; box-sizing: border-box; appearance: auto; unicode-bidi: isolate; }

        /* CSS Overflow 5 section 3.4: a scroll button is a button-like box. It gets what the button rules above and the HTML Standard's rendering section give a button. */
        ::scroll-button(*) {
          letter-spacing: initial; word-spacing: initial; line-height: initial; text-transform: initial; text-indent: initial; text-shadow: initial;
          appearance: auto; text-align: center; display: inline-block; box-sizing: border-box; align-content: center;
          font: 13.3333px Arial; cursor: default; color: buttontext; background-color: rgb(239, 239, 239); border: 2px outset rgb(0, 0, 0); padding: 1px 6px;
        }
        ::scroll-button(*):disabled { color: rgba(16, 16, 16, 0.3); background-color: rgba(239, 239, 239, 0.3); border-color: rgba(118, 118, 118, 0.3); }

        /* A select with its base appearance (CSS Forms 1 appendix A, HTML rendering of the select element). The picker is a popover anchored to its
           select; what depends on the computed appearance of the select itself is the renderer's to apply. */
        ::picker(select) {
          display: block; position: fixed; width: fit-content; height: fit-content; box-sizing: border-box; border: 1px solid; padding: 0; margin: 0;
          inset: auto; color: canvastext; background-color: canvas; overflow: auto; min-inline-size: anchor-size(self-inline); min-block-size: 1lh;
          max-block-size: stretch; position-area: self-end span-self-end; position-try-order: most-block-size;
          position-try-fallbacks: self-start span-self-end, self-end span-self-start, self-start span-self-start;
        }
        ::picker(select)::backdrop { position: fixed; inset: 0; pointer-events: none !important; }
        select::picker-icon { content: counter(fake-counter-name, disclosure-open); display: block; margin-inline-start: auto; }
        select option::checkmark { content: "\2713" / ""; }
        select option:not(:checked)::checkmark { visibility: hidden; }
        select > button:first-child { all: unset; display: contents; }
        select optgroup > legend { padding-inline: 0.5em; min-block-size: 1lh; }
        select selectedcontent > option:not(:checked) { display: none; }
        /* The tints of a select with base appearance are added in code; these tell restyling that the pointer matters here. */
        select:hover, select:active, select option:hover, select option:active { orphans: inherit; }

        meter::slider-track, meter::slider-fill { display: block; box-sizing: border-box; }
        meter::slider-track { block-size: 1em; inline-size: 100%; border: 1px solid currentColor; background-color: light-dark(transparent, rgb(255 255 255 / 4%)); }
        meter::slider-fill { block-size: 100%; background-color: currentColor; }
        """;

    public static Stylesheet Standard => StandardSheet.Value;

    public static Stylesheet Quirks => QuirksSheet.Value;

    /// <summary>The rules of MathML elements (MathML Core appendix A).</summary>
    public static Stylesheet MathMl => MathSheet.Value;

    /// <summary>The rules that apply to HTML documents and not to XML ones.</summary>
    public static Stylesheet HtmlDocumentsOnly => HtmlDocumentSheet.Value;
}

/// <summary>
/// HTML presentational attributes as the declarations they stand for (HTML 15.3 "Rendering: non-replaced elements" and
/// 15.4 "Rendering: replaced elements", "maps to the pixel length property"). They cascade as author declarations of
/// zero specificity that lose to every author rule (CSS Cascade 5 §6.3 "presentational hints").
/// </summary>
internal static class PresentationalHints
{
    // MathML Core appendix A styles some children by their place. These are hints and not rules of the user-agent sheet, where a selector
    // on a place would make an edit among any elements look at all their siblings.
    private static void MathChildHints(Node element, ref StringBuilder? sb)
    {
        Node parent = element.Parent;
        if (parent.IsNull || !parent.IsElement || parent.Namespace != ElementNamespace.MathMl)
        {
            return;
        }

        // 0, 1, or 2 for any later element child.
        int place = 0;
        for (Node s = parent.FirstChild; !s.IsNull && s.Index != element.Index && place < 2; s = s.NextSibling)
        {
            place += s.IsElement ? 1 : 0;
        }

        string name = parent.LocalName;
        switch (name)
        {
            case "semantics" or "maction" when place > 0:
                Append(ref sb, "display", "none");
                break;
            case "mfrac":
                Append(ref sb, "math-depth", "auto-add");
                Append(ref sb, "math-style", "compact");
                break;
            case "mroot" when place > 0:
                Append(ref sb, "math-depth", "add(2)");
                Append(ref sb, "math-style", "compact");
                break;
            case "msub" or "msup" or "msubsup" or "mmultiscripts" or "munder" or "mover" or "munderover" when place > 0:
                Append(ref sb, "math-depth", "add(1)");
                Append(ref sb, "math-style", "compact");
                bool under = string.Equals(parent.GetAttribute("accentunder"), "true", StringComparison.OrdinalIgnoreCase);
                bool over = string.Equals(parent.GetAttribute("accent"), "true", StringComparison.OrdinalIgnoreCase);
                if (name == "munder" ? under : name == "mover" ? over : name == "munderover" && (place == 1 ? under : over))
                {
                    Append(ref sb, "font-size", "inherit");
                }

                break;
        }
    }

    /// <summary>Whether the hints of a child of this MathML element depend on its place.</summary>
    internal static bool StylesByPlace(string parent) => parent is "semantics" or "maction" or "mroot" or "msub" or "msup" or "msubsup" or "mmultiscripts" or "munder" or "mover" or "munderover";

    private static bool IsKeyword(string value) => value.AsSpan().Trim() is [var first, ..] rest && char.IsLetter(first) && rest.IndexOf('(') < 0;

    // MathML Core section 2.1: dir, mathcolor, mathbackground, mathsize, displaystyle and scriptlevel.
    private static string? ForMath(Node element)
    {
        StringBuilder? sb = null;
        MathChildHints(element, ref sb);
        if (element.GetAttribute("dir")?.ToLowerInvariant() is { } dir && dir is "ltr" or "rtl")
        {
            Append(ref sb, "direction", dir);
        }

        foreach ((string attribute, string property) in ((string, string)[])[("mathcolor", "color"), ("mathbackground", "background-color"), ("mathsize", "font-size")])
        {
            // A value that could end the declaration is no value of the property.
            // mathsize takes a length or a percentage: a keyword, which font-size would take, is not one.
            if (element.GetAttribute(attribute) is { } value && value.AsSpan().IndexOfAny(";{}!\\") < 0 && (property != "font-size" || !IsKeyword(value)))
            {
                Append(ref sb, property, value);
            }
        }

        if (element.GetAttribute("displaystyle")?.ToLowerInvariant() is { } style && style is "true" or "false")
        {
            Append(ref sb, "math-style", style == "true" ? "normal" : "compact");
        }

        if (element.GetAttribute("scriptlevel")?.Trim() is { Length: > 0 } level && level.AsSpan(level[0] is '+' or '-' ? 1 : 0) is { Length: > 0 and < 10 } digits && digits.IndexOfAnyExceptInRange('0', '9') < 0)
        {
            Append(ref sb, "math-depth", level[0] is '+' or '-' ? "add(" + level + ")" : level);
        }

        return sb?.ToString();
    }

    /// <summary>The declarations for an element, as CSS text, or null when it has none.</summary>
    public static string? For(Node element)
    {
        if (element.Namespace == ElementNamespace.MathMl)
        {
            return ForMath(element);
        }

        if (element.Namespace != ElementNamespace.Html)
        {
            if (element.Namespace == ElementNamespace.Svg && element.HasAttributes)
            {
                // SVG 2 §6.6 "Presentation attributes".
                StringBuilder? svg = null;
                SvgPresentationAttributes.Append(element, ref svg);
                return svg?.ToString();
            }

            return null;
        }

        if (!element.HasAttributes)
        {
            return null;
        }

        string name = element.LocalName;
        StringBuilder? sb = null;

        switch (name)
        {
            case "body" or "table" or "thead" or "tbody" or "tfoot" or "tr" or "td" or "th" or "marquee":
                if (element.GetAttribute("bgcolor") is { } bg && TryLegacyColor(bg, out string bgc))
                {
                    Append(ref sb, "background-color", bgc);
                }

                // HTML 15.3.2 and 15.3.8: a background attribute that is not empty is the box's background image.
                if (name != "marquee" && element.GetAttribute("background") is { Length: > 0 } picture)
                {
                    Append(ref sb, "background-image", "url(" + CssSerializer.SerializeString(picture) + ")");
                }

                if (name == "body" && element.GetAttribute("text") is { } text && TryLegacyColor(text, out string tc))
                {
                    Append(ref sb, "color", tc);
                }

                // HTML 15.3.8 "Tables": border is the width of all four borders (1px when it does not parse), cellspacing the border spacing.
                if (name == "table" && element.GetAttribute("border") is { } frame)
                {
                    Append(ref sb, "border-width", (TryNonNegativeInteger(frame, out string bw) ? bw : "1") + "px");
                }

                if (name == "table" && element.GetAttribute("cellspacing") is { } spacing && TryNonNegativeInteger(spacing, out string sp))
                {
                    Append(ref sb, "border-spacing", sp + "px");
                }

                // HTML 15.3.8 "Tables": bordercolor colours all four borders.
                if (name == "table" && element.GetAttribute("bordercolor") is { } edge && TryLegacyColor(edge, out string ec))
                {
                    foreach (string side in new[] { "top", "right", "bottom", "left" })
                    {
                        Append(ref sb, "border-" + side + "-color", ec);
                    }
                }

                break;
            case "hr":
                // HTML 15.3.11 "The hr element".
                if (element.GetAttribute("color") is { } rule && TryLegacyColor(rule, out string rc))
                {
                    Append(ref sb, "color", rc);
                }

                bool solid = element.HasAttribute("color") || element.HasAttribute("noshade");
                if (solid)
                {
                    Append(ref sb, "border-style", "solid");
                }

                if (element.GetAttribute("width") is { } length && TryDimension(length, out string lengthValue))
                {
                    Append(ref sb, "width", lengthValue);
                }

                if (element.GetAttribute("size") is { } thickness && TryNonNegativeInteger(thickness, out string tv) && int.Parse(tv, CultureInfo.InvariantCulture) is > 0 and var px)
                {
                    // A shaded rule of size 1 keeps only its top border; a larger one has its two borders inside the size.
                    if (solid)
                    {
                        Append(ref sb, "border-width", (px / 2.0).ToString(CultureInfo.InvariantCulture) + "px");
                    }
                    else if (px == 1)
                    {
                        Append(ref sb, "border-bottom-width", "0");
                    }
                    else
                    {
                        Append(ref sb, "height", (px - 2).ToString(CultureInfo.InvariantCulture) + "px");
                    }
                }

                break;
            case "a" or "area":
                // HTML 15.3.1 "Page": the body element's link attribute colours the unvisited links of the document. (:visited matches only in the host's visited pass, see DocumentStyles.GetVisitedStyle.)
                if (element.HasAttribute("href") && BodyOf(element) is { IsNull: false } body && body.GetAttribute("link") is { } link && TryLegacyColor(link, out string lc))
                {
                    Append(ref sb, "color", lc);
                }

                break;
            case "font":
                if (element.GetAttribute("color") is { } fc && TryLegacyColor(fc, out string fcc))
                {
                    Append(ref sb, "color", fcc);
                }

                if (element.GetAttribute("face") is { Length: > 0 } face)
                {
                    Append(ref sb, "font-family", face);
                }

                if (element.GetAttribute("size") is { } size && TryFontSize(size, out string keyword))
                {
                    Append(ref sb, "font-size", keyword);
                }

                break;
            case "div" or "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                if (element.GetAttribute("align") is { } align)
                {
                    string a = align.Trim();
                    foreach (string v in new[] { "left", "right", "center", "justify" })
                    {
                        if (string.Equals(a, v, StringComparison.OrdinalIgnoreCase))
                        {
                            Append(ref sb, "text-align", v);
                            break;
                        }
                    }
                }

                break;
        }

        // HTML 15.4.3 "Images" and 15.4.2: which elements map width and height to the dimension properties, and which to aspect-ratio.
        bool imageInput = name == "input" && element.GetAttribute("type") is { } inputType && string.Equals(inputType.Trim(), "image", StringComparison.OrdinalIgnoreCase);
        if (name is "img" or "video" or "iframe" or "embed" or "object" or "table" or "td" or "th" or "marquee" || imageInput)
        {
            // HTML 15.3.8: the widths of a table and of a cell, and the height of a cell, ignore zero.
            if (element.GetAttribute("width") is { } w && TryDimension(w, out string wv) && !(name is "table" or "td" or "th" && IsZero(wv)))
            {
                Append(ref sb, "width", wv);
            }

            if (element.GetAttribute("height") is { } h && TryDimension(h, out string hv) && !(name is "td" or "th" && IsZero(hv)))
            {
                Append(ref sb, "height", hv);
            }
        }

        // HTML 15.3.8: a column's width and a row's height are dimension properties too.
        if (name == "col" && element.GetAttribute("width") is { } columnWidth && TryDimension(columnWidth, out string cwd))
        {
            Append(ref sb, "width", cwd);
        }
        else if (name == "tr" && element.GetAttribute("height") is { } rowHeight && TryDimension(rowHeight, out string rhd))
        {
            Append(ref sb, "height", rhd);
        }

        if ((name is "img" or "video" || imageInput) && element.GetAttribute("width") is { } rw && element.GetAttribute("height") is { } rh
            && TryDimension(rw, out string rwv) && TryDimension(rh, out string rhv) && !rwv.EndsWith('%') && !rhv.EndsWith('%'))
        {
            // "using dimension rules": both values parse as dimensions and neither is a percentage.
            Append(ref sb, "aspect-ratio", "auto " + rwv[..^2] + " / " + rhv[..^2]);
        }
        else if (name == "canvas" && element.GetAttribute("width") is { } cw && element.GetAttribute("height") is { } ch
            && TryNonNegativeInteger(cw, out string cwv) && TryNonNegativeInteger(ch, out string chv))
        {
            Append(ref sb, "aspect-ratio", "auto " + cwv + " / " + chv);
        }

        if (name is "img" or "object" or "embed" or "marquee" || imageInput)
        {
            // HTML 15.4.3 "Images": hspace and vspace are margins, border a solid border.
            if (element.GetAttribute("hspace") is { } hs && TryDimension(hs, out string hsv))
            {
                Append(ref sb, "margin-left", hsv);
                Append(ref sb, "margin-right", hsv);
            }

            if (element.GetAttribute("vspace") is { } vs && TryDimension(vs, out string vsv))
            {
                Append(ref sb, "margin-top", vsv);
                Append(ref sb, "margin-bottom", vsv);
            }

            if (name is not ("embed" or "marquee") && element.GetAttribute("border") is { } box && TryNonNegativeInteger(box, out string boxWidth) && boxWidth != "0")
            {
                Append(ref sb, "border-width", boxWidth + "px");
                Append(ref sb, "border-style", "solid");
            }
        }

        // HTML 15.4.1 "Embedded content": a frameborder that is zero or no number removes the border.
        if (name == "iframe" && element.GetAttribute("frameborder") is { } border && !(TryNonNegativeInteger(border.Replace('-', ' ').TrimStart(), out string fb) && fb != "0"))
        {
            Append(ref sb, "border-width", "0");
        }

        if (name is "td" or "th" && element.HasAttribute("nowrap"))
        {
            Append(ref sb, "white-space", "nowrap");
        }

        return sb?.ToString();
    }

    /// <summary>The body element's <c>link</c> attribute, which every link of the document takes its colour from, or null.</summary>
    public static string? BodyLinkColor(Document document)
    {
        Node root = document.DocumentElement;
        return root.IsNull || BodyOf(root) is not { IsNull: false } body ? null : body.GetAttribute("link");
    }

    /// <summary>Whether the links of a document take their colour from its body element, so that their hints read beyond their own attributes.</summary>
    public static bool BodyColorsLinks(Document document)
    {
        Node root = document.DocumentElement;
        return !root.IsNull && BodyOf(root) is { IsNull: false } body && body.GetAttribute("link") is not null;
    }

    // The body element of the document (HTML 3.1.3): the first body child of the root element.
    private static Node BodyOf(Node element)
    {
        Node root = element.Document!.DocumentElement;
        if (root.IsNull)
        {
            return default;
        }

        for (Node c = root.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.IsElement && c.Namespace == ElementNamespace.Html && c.LocalName == "body")
            {
                return c;
            }
        }

        return default;
    }

    private static void Append(ref StringBuilder? sb, string property, string value)
    {
        sb ??= new StringBuilder();
        sb.Append(property).Append(": ").Append(value).Append("; ");
    }

    /// <summary>HTML 2.3.4.1 "rules for parsing non-negative integers": an optional sign, digits, anything after them ignored; a negative result (other than -0) is an error.</summary>
    private static bool TryNonNegativeInteger(string input, out string number)
    {
        number = string.Empty;
        int i = 0;
        while (i < input.Length && input[i] is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            i++;
        }

        bool negative = false;
        if (i < input.Length && input[i] is '+' or '-')
        {
            negative = input[i] == '-';
            i++;
        }

        int start = i;
        while (i < input.Length && input[i] is >= '0' and <= '9')
        {
            i++;
        }

        if (i == start)
        {
            return false;
        }

        string digits = input[start..i].TrimStart('0');
        if (digits.Length == 0)
        {
            digits = "0";
        }

        if (digits.Length > 9 || negative && digits != "0")
        {
            return false;
        }

        number = digits;
        return true;
    }

    /// <summary>HTML 2.3.5 "rules for parsing dimension values", reduced to a CSS length or percentage.</summary>
    private static bool IsZero(string dimension) => !dimension.AsSpan().TrimEnd("px%").ContainsAnyExcept('0', '.');

    private static bool TryDimension(string input, out string css)
    {
        css = string.Empty;
        int i = 0;
        while (i < input.Length && input[i] is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            i++;
        }

        int start = i;
        while (i < input.Length && input[i] is >= '0' and <= '9')
        {
            i++;
        }

        if (i == start)
        {
            return false;
        }

        string number = input[start..i];
        if (i < input.Length && input[i] == '.')
        {
            int f = ++i;
            while (i < input.Length && input[i] is >= '0' and <= '9')
            {
                i++;
            }

            if (i > f)
            {
                number += "." + input[f..i];
            }
        }

        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value))
        {
            return false;
        }

        // The number as CSS writes it: "00523" is 523 in a computed value.
        string text = value.ToString(CultureInfo.InvariantCulture);
        css = (i < input.Length && input[i] == '%')
            ? text + "%"
            : text + "px";
        return true;
    }

    private static bool TryFontSize(string input, out string keyword)
    {
        keyword = string.Empty;
        string s = input.Trim();
        if (s.Length == 0)
        {
            return false;
        }

        int sign = 0;
        if (s[0] == '+')
        {
            sign = 1;
            s = s[1..];
        }
        else if (s[0] == '-')
        {
            sign = -1;
            s = s[1..];
        }

        int i = 0;
        while (i < s.Length && s[i] is >= '0' and <= '9' && i < 9)
        {
            i++;
        }

        if (i == 0)
        {
            return false;
        }

        int value = int.Parse(s[..i], CultureInfo.InvariantCulture);
        if (sign == 1)
        {
            value = 3 + value;
        }
        else if (sign == -1)
        {
            value = 3 - value;
        }

        value = Math.Clamp(value, 1, 7);
        keyword = value switch
        {
            1 => "x-small",
            2 => "small",
            3 => "medium",
            4 => "large",
            5 => "x-large",
            6 => "xx-large",
            _ => "xxx-large",
        };
        return true;
    }

    /// <summary>HTML 2.3.4.4 "rules for parsing a legacy colour value", giving a CSS colour.</summary>
    internal static bool TryLegacyColor(string input, out string css)
    {
        css = string.Empty;
        string s = input.Trim(' ', '\t', '\n', '\r', '\f');
        if (s.Length == 0 || string.Equals(s, "transparent", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        bool letters = true;
        foreach (char c in s)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'))
            {
                letters = false;
                break;
            }
        }

        if (letters && CssColor.TryParse(s, out CssColor named) && !named.IsCurrentColor && named.SystemName is null)
        {
            css = s.AsciiLower();
            return true;
        }

        if (s.Length == 4 && s[0] == '#' && IsHex(s[1]) && IsHex(s[2]) && IsHex(s[3]))
        {
            css = "#" + s[1] + s[1] + s[2] + s[2] + s[3] + s[3];
            return true;
        }

        var sb = new StringBuilder(s.Length);
        foreach (Rune r in s.EnumerateRunes())
        {
            if (r.Value > 0xFFFF)
            {
                sb.Append("00");
            }
            else
            {
                sb.Append((char)r.Value);
            }
        }

        s = sb.ToString();
        if (s.Length > 128)
        {
            s = s[..128];
        }

        if (s.Length > 0 && s[0] == '#')
        {
            s = s[1..];
        }

        var hex = new StringBuilder(s.Length + 2);
        foreach (char c in s)
        {
            hex.Append(IsHex(c) ? c : '0');
        }

        while (hex.Length == 0 || hex.Length % 3 != 0)
        {
            hex.Append('0');
        }

        int len = hex.Length / 3;
        string r1 = hex.ToString(0, len);
        string g1 = hex.ToString(len, len);
        string b1 = hex.ToString(2 * len, len);
        if (len > 8)
        {
            r1 = r1[(len - 8)..];
            g1 = g1[(len - 8)..];
            b1 = b1[(len - 8)..];
            len = 8;
        }

        while (len > 2 && r1[0] == '0' && g1[0] == '0' && b1[0] == '0')
        {
            r1 = r1[1..];
            g1 = g1[1..];
            b1 = b1[1..];
            len--;
        }

        if (len > 2)
        {
            r1 = r1[..2];
            g1 = g1[..2];
            b1 = b1[..2];
        }

        css = "#" + Pad(r1) + Pad(g1) + Pad(b1);
        return true;

        static string Pad(string x) => x.Length == 1 ? "0" + x : x;
    }

    private static bool IsHex(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
}
