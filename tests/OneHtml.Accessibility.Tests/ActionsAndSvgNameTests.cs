using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>Names and roles around <c>aria-actions</c>, a slot's <c>aria-label</c> and SVG links written with XLink attributes.</summary>
public sealed class ActionsAndSvgNameTests
{
    private static AxNode Node(string html, string id)
    {
        Document document = Document.Parse("<!doctype html><body>" + html);
        AccessibilityTree tree = AccessibilityTree.Build(document, DocumentStyles.Create(document));
        return tree.Find(document.Root.QuerySelector("#" + id))!;
    }

    [Theory]
    [InlineData("<button id=t aria-actions=e>Save <span id=e>Edit</span></button>", "Save")]
    [InlineData("<button id=t aria-actions='o c'>File <span id=o>Open</span> <div><span id=c>Close</span></div></button>", "File")]
    [InlineData("<button id=t>Save <span id=e>Edit</span></button>", "Save Edit")]
    public void What_aria_actions_names_is_no_part_of_the_name_from_content(string html, string name) =>
        Assert.Equal(name, Node(html, "t").Name.Value);

    [Fact]
    public void The_aria_label_of_a_slot_in_a_shadow_tree_is_not_read_for_a_name()
    {
        Document document = Document.Parse("<!doctype html><body><label id=l><div><template shadowrootmode=open>foo <slot aria-label=label></slot> bar</template>slotted</div></label><button id=t aria-labelledby=l></button>");
        AccessibilityTree tree = AccessibilityTree.Build(document, DocumentStyles.Create(document));
        Assert.Equal("foo slotted bar", tree.Find(document.Root.QuerySelector("#t"))!.Name.Value);
    }

    [Theory]
    [InlineData("<svg><a id=t xlink:href='#' xlink:title='circle link'><circle r=1></circle></a></svg>", "circle link")]
    [InlineData("<svg><a id=t href='#' xlink:title='old'><title>new</title></a></svg>", "new")]
    public void An_svg_link_written_with_xlink_is_a_link_with_its_title(string html, string name)
    {
        AxNode node = Node(html, "t");
        Assert.Equal(("link", name), (node.Role, node.Name.Value));
    }
}
