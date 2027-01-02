using System;
using System.Collections.Generic;
using OneRender.Forms;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender;

public sealed partial class HtmlPage
{
    private bool _pseudoComparable;

    // Rules the comparison below does not follow: those naming pseudo-elements built with their boxes, and those that matter only when the
    // page has something for them to apply to (a first line or letter, a file control).
    private static readonly string[] s_builtWithBoxes = ["::scroll-", "::column"];
    private bool _rulesBuiltWithBoxes, _selectPartRules, _lineRules, _fileButtonRules, _builtPartRules;

    private void ReadPseudoRules(StyleSource styles)
    {
        _sliderOnlyDynamic = DynamicPseudoRulesAreSliderOnly(styles);
        _rulesBuiltWithBoxes = _selectPartRules = _lineRules = _fileButtonRules = _builtPartRules = false;
        foreach (StyleSheetInfo info in styles.ToSnapshot().Sheets)
        {
            if (info.Origin != StyleOrigin.Author)
            {
                continue;
            }

            Stylesheet sheet = info.Sheet;
            foreach (string name in s_builtWithBoxes)
            {
                _rulesBuiltWithBoxes |= sheet.Mentions(name);
            }

            // The parts of a colour or date field are styled when the control's box is made, and not again.
            _builtPartRules |= sheet.Mentions("color-swatch") || sheet.Mentions("::-webkit-datetime");

            _selectPartRules |= sheet.Mentions("::picker") || sheet.Mentions("::checkmark");

            _lineRules |= sheet.Mentions(":first-line") || sheet.Mentions(":first-letter");
            _fileButtonRules |= sheet.Mentions("::file-selector") || sheet.Mentions("::-webkit-file-upload");
        }

        _pseudoComparable = styles.HasInteractivePseudoElementRules && !_rulesBuiltWithBoxes && !_selectPartRules && !_lineRules && !_fileButtonRules;
    }

    // The picker and the check mark are parts of a select (CSS Forms 1): without one their rules make no box.
    private static bool HasSelect(Document document)
    {
        var all = document.InTreeOrder;
        for (int i = 0; i < all.Count; i++)
        {
            Node node = all[i];
            if (node.IsElement && node.LocalName == "select")
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasFieldWithParts(Document document)
    {
        var all = document.InTreeOrder;
        for (int i = 0; i < all.Count; i++)
        {
            Node node = all[i];
            if (node.IsElement && node.LocalName == "input" && node.GetAttribute("type") is { } type)
            {
                foreach (string name in s_fieldsWithParts)
                {
                    if (string.Equals(type, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static readonly string[] s_fieldsWithParts = ["color", "date", "time", "month", "week", "datetime-local"];

    // Whether a pseudo-element rule the comparison does not follow has something on this page to apply to under these styles. When none
    // does, the page can be kept although its sheets name one.
    private bool UncomparedPseudoRulesApply(StyleSource styles)
    {
        bool lineRules = _lineRules;
        if (_rulesBuiltWithBoxes || (_selectPartRules && HasSelect(styles.Document)) || (lineRules && (Styled.HasSplitText || Styled.HasLineSplit)))
        {
            return true;
        }

        if (!lineRules && !_fileButtonRules)
        {
            return false;
        }

        Document document = styles.Document;
        var all = document.InTreeOrder;
        for (int i = 0; i < all.Count; i++)
        {
            Node node = all[i];
            if (!node.IsElement)
            {
                continue;
            }

            if (_fileButtonRules && node.LocalName == "input" && string.Equals(node.GetAttribute("type"), "file", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (lineRules && (styles.GetPseudoStyle(node, PseudoElementKind.FirstLine) is not null || styles.GetPseudoStyle(node, PseudoElementKind.FirstLetter) is not null))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a view in which any style may differ can be shown by computing every styled node again. First lines and letters are
    /// followed by the mutation that asks; what no restyle follows is built again with <see cref="AddBuiltOnFullRestyle"/>. Scroll
    /// buttons, markers and columns are boxes beside their element, which only a build of the page makes.
    /// </summary>
    internal bool CanTakeFullRestyle() => !_rulesBuiltWithBoxes && Styled.ScrollParts.Count == 0;

    // The elements a restyle of everything has to build again: those whose generated content or marker is split into pictures and
    // text, and the controls whose parts have rules of their own.
    private void AddBuiltOnFullRestyle(StyledTree st, Document document, ref List<int>? into)
    {
        bool split = st.HasSplitText;
        if (!split && !_fileButtonRules && !_selectPartRules)
        {
            return;
        }

        for (int i = 1; i < st.Capacity; i++)
        {
            if (st.IsFreeSlot(i) || st.ParentOf(i) < 0)
            {
                continue;
            }

            var kind = (StyledNodeKind)st.KindOf(i);
            if (split && kind is StyledNodeKind.Before or StyledNodeKind.After or StyledNodeKind.Marker && HoldsPicture(st, i))
            {
                (into ??= []).Add(st.ParentOf(i));
            }
            else if (kind == StyledNodeKind.Element && st.SourceIndexOf(i) >= 0)
            {
                Node node = document.GetNode(st.SourceIndexOf(i));
                if ((_selectPartRules && node.LocalName == "select")
                    || (_fileButtonRules && node.LocalName == "input" && string.Equals(node.GetAttribute("type"), "file", StringComparison.OrdinalIgnoreCase)))
                {
                    (into ??= []).Add(i);
                }
            }
        }
    }

    private static bool HoldsPicture(StyledTree st, int node)
    {
        if (st.ReplacedOf(node) != ReplacedKind.None)
        {
            return true;
        }

        for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
        {
            if (st.ReplacedOf(c) != ReplacedKind.None)
            {
                return true;
            }
        }

        return false;
    }

    private enum PseudoChange
    {
        None,
        Rebuild,
    }

    // Whether the ::before, ::after and ::marker boxes of an element are still the ones its cascade asks for. A box whose style alone moved is
    // marked for restyle; Rebuild says a box comes, goes or shows other content, so the element is built again.
    private static PseudoChange ComparePseudoBoxes(StyledTree st, StyleSource styles, int node, bool attributesChanged)
    {
        if (st.ReplacedOf(node) != ReplacedKind.None)
        {
            return PseudoChange.None;
        }

        int before = -1, after = -1, marker = -1;
        for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
        {
            switch ((StyledNodeKind)st.KindOf(c))
            {
                case StyledNodeKind.Before:
                    before = c;
                    break;
                case StyledNodeKind.After:
                    after = c;
                    break;
                case StyledNodeKind.Marker:
                    marker = c;
                    break;
            }
        }

        Node element = styles.Document.GetNode(st.SourceIndexOf(node));
        ref readonly ComputedValues own = ref st.Styles[st.StyleOf(node)];
        if (own.Display.IsNone)
        {
            return PseudoChange.None; // no boxes of its own to generate into
        }

        if (Compare(st, styles, element, PseudoElementKind.Before, before, attributesChanged) == PseudoChange.Rebuild
            || Compare(st, styles, element, PseudoElementKind.After, after, attributesChanged) == PseudoChange.Rebuild)
        {
            return PseudoChange.Rebuild;
        }

        if (ComparePickerIcon(st, styles, node, element) == PseudoChange.Rebuild)
        {
            return PseudoChange.Rebuild;
        }

        bool listStyled = own.ListStyleTypeIsString || own.ListStyleType != "none" || !own.ListStyleImage.Equals(ImageSpec.None);
        return own.Display.IsListItem ? Compare(st, styles, element, PseudoElementKind.Marker, marker, attributesChanged, listStyled) : PseudoChange.None;
    }

    // The icon of a select with base appearance is a box of its own that a restyle does not reach: any change of its rules builds it again.
    private static PseudoChange ComparePickerIcon(StyledTree st, StyleSource styles, int node, Node element)
    {
        if (!st.TagNameOf(node).Equals("select", StringComparison.Ordinal) || st.Styles[st.StyleOf(node)].Control != ControlKind.None)
        {
            return PseudoChange.None;
        }

        int icon = -1;
        for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
        {
            if (st.PseudoOf(c) == PseudoElementKind.PickerIcon)
            {
                icon = c;
            }
        }

        ComputedStyle? now = styles.GetPseudoStyle(element, PseudoElementKind.PickerIcon);
        if (icon >= 0)
        {
            return now is not null && st.ComputedSourceOf(icon) is { } then && then.ValueEquals(now) ? PseudoChange.None : PseudoChange.Rebuild;
        }

        return now is null || now.Display.Kind == DisplayKind.None || now.GetPropertyValue("content") is "none" or "normal" ? PseudoChange.None : PseudoChange.Rebuild;
    }

    private static PseudoChange Compare(StyledTree st, StyleSource styles, Node element, PseudoElementKind kind, int box, bool attributesChanged, bool listStyled = false)
    {
        // As the build does: without declared content there is no ::before or ::after box, and asking first computes nothing.
        if (box < 0 && kind is PseudoElementKind.Before or PseudoElementKind.After && !styles.HasGeneratedContent(element, kind))
        {
            return PseudoChange.None;
        }

        ComputedStyle? now = styles.GetPseudoStyle(element, kind);
        if (box < 0)
        {
            // A list item's marker has a box although its content is normal, unless list-style makes none.
            bool none = now is null || now.Display.Kind == DisplayKind.None
                || now.GetPropertyValue("content") is "none" || (!listStyled && now.GetPropertyValue("content") is "normal");
            return none ? PseudoChange.None : PseudoChange.Rebuild;
        }

        ComputedStyle? then = st.ComputedSourceOf(box);
        if (ReferenceEquals(then, now))
        {
            return PseudoChange.None;
        }

        if (then is null || now is null)
        {
            return PseudoChange.Rebuild;
        }

        string content = now.GetPropertyValue("content");
        if (attributesChanged && content.Contains("attr(", StringComparison.OrdinalIgnoreCase))
        {
            return PseudoChange.Rebuild;
        }

        if (then.ValueEquals(now))
        {
            return PseudoChange.None;
        }

        if (!string.Equals(then.GetPropertyValue("content"), content, StringComparison.Ordinal) || !then.Display.Equals(now.Display))
        {
            return PseudoChange.Rebuild;
        }

        st.MarkStyleDirty(box);
        return PseudoChange.None;
    }

    // After a change of state, the pseudo-element boxes that can have moved are those of the elements whose own style changed and of those
    // the cascade names for its pseudo-element rules. When the rules cannot name them, every element is looked at.
    private void ComparePseudoBoxesAfterStateChange(StyledTree st, StyleSource styles, ReadOnlySpan<int> changed, ref List<int>? stale)
    {
        if (!styles.TryGetPseudoElementReach(out ReadOnlySpan<int> reach))
        {
            ComparePseudoBoxesInside(st, styles, [0], ref stale);
            return;
        }

        foreach (int source in changed)
        {
            ComparePseudoBoxesOf(st, styles, source, ref stale);
        }

        foreach (int source in reach)
        {
            // The changed elements are listed in order.
            if (changed.BinarySearch(source) < 0)
            {
                ComparePseudoBoxesOf(st, styles, source, ref stale);
            }
        }
    }

    private void ComparePseudoBoxesOf(StyledTree st, StyleSource styles, int source, ref List<int>? stale)
    {
        StyledNode n = st.FindBySource(source);
        if (!n.IsNull)
        {
            ComparePseudoBoxesAt(st, styles, n.Index, ref stale);
        }
    }

    // Every element inside the given ones, themselves included: what a container query decides for a pseudo-element.
    private void ComparePseudoBoxesInside(StyledTree st, StyleSource styles, ReadOnlySpan<int> sources, ref List<int>? stale)
    {
        var stack = new Stack<int>();
        foreach (int source in sources)
        {
            StyledNode root = source == 0 ? default : st.FindBySource(source);
            if (source == 0)
            {
                stack.Push(0);
            }
            else if (!root.IsNull)
            {
                stack.Push(root.Index);
            }
        }

        var seen = new HashSet<int>();
        while (stack.Count > 0)
        {
            int node = stack.Pop();
            if (!seen.Add(node))
            {
                continue;
            }

            for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
            {
                if (st.KindOf(c) == (byte)StyledNodeKind.Element)
                {
                    stack.Push(c);
                }
            }

            ComparePseudoBoxesAt(st, styles, node, ref stale);
        }
    }

    // Elements asked for their pseudo-element boxes, so that tests can hold a change of state to what it reaches.
    internal int PseudoElementsCompared;

    // The content box of a details element takes its style from the element's ::details-content rules, which the element's own style says
    // nothing about, and has generated boxes of its own.
    private PseudoChange CompareDetailsContent(StyledTree st, StyleSource styles, int node)
    {
        if (_front is null || !st.TagNameOf(node).Equals("details", StringComparison.Ordinal))
        {
            return PseudoChange.None;
        }

        Node element = styles.Document.GetNode(st.SourceIndexOf(node));
        int content = -1, before = -1, after = -1;
        for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
        {
            if (_front.IsDetailsContent(c))
            {
                content = c;
            }
        }

        if (content >= 0)
        {
            st.MarkStyleDirty(content);
            for (int c = st.FirstChildOf(content); c >= 0; c = st.NextSiblingOf(c))
            {
                before = (StyledNodeKind)st.KindOf(c) == StyledNodeKind.Before ? c : before;
                after = (StyledNodeKind)st.KindOf(c) == StyledNodeKind.After ? c : after;
            }
        }

        return Compare(st, styles, element, PseudoElementKind.DetailsContentBefore, before, false) == PseudoChange.Rebuild
            || Compare(st, styles, element, PseudoElementKind.DetailsContentAfter, after, false) == PseudoChange.Rebuild
            ? PseudoChange.Rebuild : PseudoChange.None;
    }

    private void ComparePseudoBoxesAt(StyledTree st, StyleSource styles, int node, ref List<int>? stale)
    {
        PseudoElementsCompared++;
        for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
        {
            if (st.KindOf(c) == (byte)StyledNodeKind.Text && st.SourceIndexOf(c) < 0 && st.Styles[st.StyleOf(node)].Control != ControlKind.None)
            {
                st.MarkStyleDirty(c); // a placeholder takes its colour from the control's ::placeholder rules
            }
        }

        if (st.KindOf(node) == (byte)StyledNodeKind.Element && _front is not null && _front.ScrollbarMoved(st, styles, node))
        {
            st.MarkStyleDirty(node);
        }

        if (st.KindOf(node) == (byte)StyledNodeKind.Element && st.SourceIndexOf(node) >= 0
            && (ComparePseudoBoxes(st, styles, node, false) == PseudoChange.Rebuild || CompareDetailsContent(st, styles, node) == PseudoChange.Rebuild))
        {
            (stale ??= []).Add(node);
        }
    }
}
