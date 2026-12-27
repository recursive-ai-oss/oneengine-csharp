using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>scroll-state()</c> queries, the CSSOM text of container conditions and the grammar of the <c>@supports</c> rule.</summary>
public class ContainerStateQueryTests
{
    private static string Value(string rules, ContainerScroll state, string property = "--m", string container = "")
    {
        Document d = Document.Parse("<style>#c{container-type:scroll-state;" + container + "} #t{--m:no} " + rules + "</style><div id=c><p id=t>x</p></div>");
        var sizes = ContainerSizes.Create([new KeyValuePair<Node, ContainerSize>(d.GetElementById("c"), new ContainerSize(100, 100) { Scroll = state })]);
        DocumentStyles s = DocumentStyles.Create(d, StyleContext.Default.WithContainerSizes(sizes));
        return s.GetStyle(d.GetElementById("t")).GetPropertyValue(property);
    }

    [Theory]
    [InlineData("scroll-state(scrollable)", ContainerScroll.ScrollableBottom, "", "yes")]
    [InlineData("scroll-state(scrollable: top)", ContainerScroll.ScrollableBottom, "", "no")]
    [InlineData("scroll-state(scrollable: block-end)", ContainerScroll.ScrollableBottom, "", "yes")]
    [InlineData("scroll-state(scrollable: none)", ContainerScroll.None, "", "yes")]
    [InlineData("scroll-state(stuck: inline-start)", ContainerScroll.StuckRight, "direction:rtl", "yes")]
    [InlineData("scroll-state(scrolled: block-start)", ContainerScroll.ScrolledRight, "writing-mode:vertical-rl", "yes")]
    [InlineData("scroll-state(snapped: both)", ContainerScroll.SnappedX, "", "no")]
    [InlineData("scroll-state((stuck: top) and (not (stuck: left)))", ContainerScroll.StuckTop, "", "yes")]
    [InlineData("scroll-state(stuck: auto)", ContainerScroll.None, "", "no")]
    public void A_scroll_state_query_reads_the_state_the_layout_engine_gave(string query, ContainerScroll state, string container, string expected) =>
        Assert.Equal(expected, Value("@container " + query + " { #t{--m:yes} }", state, container: container));

    [Theory]
    [InlineData("  --NAMe   ", "--NAMe")]
    [InlineData("NAMe   (inline-sizE  < 1300px )", "NAMe (inline-size < 1300px)")]
    [InlineData("(  wiDTh  ),(height)", "(width), (height)")]
    [InlineData("STYLE(--foo: bar)", "style(--foo: bar)")]
    [InlineData("scroll-state(  ( stuck: BOTTOM) OR ( STUCK: inline-START  ) )", "scroll-state((stuck: bottom) or (stuck: inline-start))")]
    [InlineData("scroll-state(        stuck:top)", "scroll-state(stuck: top)")]
    [InlineData("scroll-STate(stuck:    )", "scroll-STate(stuck:    )")]
    public void Condition_text_is_canonical_where_understood(string prelude, string expected)
    {
        IReadOnlyList<ContainerConditionText>? list = ContainerConditionText.ParseList(CssTree.ParseComponentValueList(prelude).Values);
        Assert.NotNull(list);
        Assert.Equal(expected, string.Join(", ", list.Select(c => c.ToString())));
    }

    [Theory]
    [InlineData("")]
    [InlineData("inherit (width)")]
    [InlineData("default (width)")]
    [InlineData("none (width)")]
    [InlineData("(width),")]
    public void An_invalid_container_prelude_has_no_conditions(string prelude) =>
        Assert.Null(ContainerConditionText.ParseList(CssTree.ParseComponentValueList(prelude).Values));

    private static string Color(string css)
    {
        Document d = Document.Parse("<style>" + css + "</style><p id=t>x</p>");
        return DocumentStyles.Create(d).GetStyle(d.GetElementById("t")).GetPropertyValue("color");
    }

    [Theory]
    [InlineData("@supports color: red {p{color:red}}", "green")]
    [InlineData("@supports not unknown() {p{color:red}}", "red")]
    [InlineData("@supports not () {p{color:red}}", "red")]
    [InlineData("@supports selector(::-webkit-unknown) {p{color:red}}", "green")]
    [InlineData("@supports selector(input::-webkit-slider-thumb) {p{color:red}}", "red")]
    [InlineData("@supports selector(::details-content::before) {p{color:red}}", "red")]
    public void The_supports_rule_follows_its_own_grammar(string rule, string expected) =>
        Assert.Equal(expected, Color("p{color:green} " + rule));

    [Theory]
    [InlineData("@namespace x 'urn:a'; @supports selector(x|p) {p{color:red}}", "red")]
    [InlineData("@namespace x 'urn:a'; @supports (color:red) {} @namespace y 'urn:b'; @supports selector(y|p) {p{color:red}}", "green")]
    public void Selectors_in_a_condition_use_the_namespaces_declared_before_any_rule(string css, string expected) =>
        Assert.Equal(expected, Color(css.Replace("@supports selector", "p{color:green} @supports selector", System.StringComparison.Ordinal)));

    [Theory]
    [InlineData("style((--a: b) or ( prop: val  ))", "style((--a: b) or ( prop: val  ))")]
    [InlineData("style(  ( --a: b) OR ( --c )  )", "style((--a: b) or (--c))")]
    [InlineData("style((not ((--foo: BAR))))", "style((not ((--foo: BAR))))")]
    [InlineData("style(--\\{foo: bar)", "style(--\\{foo: bar)")]
    public void A_style_query_keeps_its_parentheses(string prelude, string expected) =>
        Assert.Equal(expected, ContainerConditionText.ParseList(CssTree.ParseComponentValueList(prelude).Values)![0].Query);

    [Theory]
    [InlineData("style(--x: unset)", "yes")]
    [InlineData("style(--x: initial)", "yes")]
    [InlineData("style(--y: initial)", "no")]
    [InlineData("style(--y: 1 !important)", "yes")]
    [InlineData("style(--y: attr(data-n))", "no")]
    public void A_style_query_reads_wide_keywords_and_the_containers_values(string query, string expected)
    {
        Document d = Document.Parse("<style>#c{--y:1} #t{--m:no} @container " + query + " { #t{--m:yes} }</style><div id=c data-n=2><p id=t>x</p></div>");
        Assert.Equal(expected, DocumentStyles.Create(d).GetStyle(d.GetElementById("t")).GetPropertyValue("--m"));
    }
}
