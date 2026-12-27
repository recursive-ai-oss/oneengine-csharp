using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The states the host gives scroll markers, marker groups and scroll buttons, and the pseudo-classes written after them (CSS Overflow 5 section 3).</summary>
public class ScrollPartStateTests
{
    private const string Styled = """
        <!doctype html><style>
          div::scroll-marker { color: red }
          div::scroll-marker:hover { color: green }
          div::scroll-marker:focus-visible { background-color: gold }
          #s::scroll-marker-group:focus-within { color: blue }
          #s::scroll-button(right):active { color: teal }
        </style><div id=s><div id=a></div><div id=b></div></div>
        """;

    private static Document Parse() => Document.Parse(Encoding.UTF8.GetBytes(Styled));

    private static string Color(ComputedStyle? style) => style!.GetPropertyValue("color");

    [Fact]
    public void A_part_matches_by_its_own_states_and_not_its_elements()
    {
        Document doc = Parse();
        Node s = doc.GetElementById("s"), a = doc.GetElementById("a"), b = doc.GetElementById("b");
        var styles = DocumentStyles.Create(doc, StyleContext.Default with { Hover = a });
        Assert.Equal("red", Color(styles.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)));

        DocumentStyles with = styles.WithContext(styles.Context.WithScrollPartStates(
        [
            (a, PseudoElementKind.ScrollMarker, ScrollPartStates.Hover),
            (s, PseudoElementKind.ScrollMarkerGroup, ScrollPartStates.FocusWithin),
            (s, PseudoElementKind.ScrollButtonRight, ScrollPartStates.Active),
        ]));
        Assert.Equal("green", Color(with.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)));
        Assert.Equal("red", Color(with.GetPseudoStyle(b, PseudoElementKind.ScrollMarker)));
        Assert.Equal("blue", Color(with.GetPseudoStyle(s, PseudoElementKind.ScrollMarkerGroup)));
        Assert.Equal("teal", Color(with.GetPseudoStyle(s, PseudoElementKind.ScrollButtonRight)));
    }

    [Fact]
    public void A_live_change_rebuilds_the_parts_it_moves_and_a_snapshot_keeps_them()
    {
        Document doc = Parse();
        Node a = doc.GetElementById("a");
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc));
        Assert.Equal("red", Color(live.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)));

        live.SetScrollPartStates([(a, PseudoElementKind.ScrollMarker, ScrollPartStates.Hover | ScrollPartStates.FocusVisible)]);
        ComputedStyle marker = live.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)!;
        Assert.Equal("green", Color(marker));
        Assert.Equal("gold", marker.GetPropertyValue("background-color"));
        Assert.Equal("green", Color(live.ToSnapshot().GetPseudoStyle(a, PseudoElementKind.ScrollMarker)));
        Assert.Single(live.GetContext().ScrollPartStates);

        live.SetScrollPartStates(null);
        Assert.Equal("red", Color(live.GetPseudoStyle(a, PseudoElementKind.ScrollMarker)));
    }

    [Theory]
    [InlineData("::column:hover")]
    [InlineData("#s::column:focus")]
    public void A_column_box_takes_no_pseudo_class(string selector) => Assert.False(SelectorList.IsValid(selector));
}
