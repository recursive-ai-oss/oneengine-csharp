using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The parts of a select with a picker (CSS Forms 1): <c>::picker(select)</c>, <c>::picker-icon</c> and <c>::checkmark</c>.</summary>
public class SelectPickerPartTests
{
    private static ComputedStyle? Part(string html, string id, PseudoElementKind kind)
    {
        Document doc = Document.Parse(html);
        return DocumentStyles.Create(doc).GetPseudoStyle(doc.GetElementById(id), kind);
    }

    [Theory]
    [InlineData("select::picker(select)", "s", PseudoElementKind.Picker)]
    [InlineData("select::picker-icon", "s", PseudoElementKind.PickerIcon)]
    [InlineData("option::checkmark", "o", PseudoElementKind.Checkmark)]
    public void A_rule_styles_the_part(string selector, string id, PseudoElementKind kind)
    {
        ComputedStyle style = Part($"<style>{selector}{{outline-width:7px;outline-style:solid}}</style><select id=s><option id=o>a</option></select>", id, kind)!;
        Assert.Equal("7px", style.GetPropertyValue("outline-width"));
    }

    [Theory]
    [InlineData(PseudoElementKind.Picker)]
    [InlineData(PseudoElementKind.PickerIcon)]
    [InlineData(PseudoElementKind.Checkmark)]
    public void Other_elements_have_no_such_part(PseudoElementKind kind) =>
        Assert.Null(Part("<style>*::picker(select),*::picker-icon,*::checkmark{color:red}</style><div id=d></div>", "d", kind));

    [Fact]
    public void Only_the_select_picker_is_a_selector()
    {
        ComputedStyle picker = Part("<style>select::picker(input){color:rgb(1, 2, 3)}</style><select id=s></select>", "s", PseudoElementKind.Picker)!;
        Assert.NotEqual("rgb(1, 2, 3)", picker.GetPropertyValue("color"));
    }

    [Fact]
    public void The_user_agent_gives_the_picker_its_popover_box_and_the_checkmark_its_mark()
    {
        ComputedStyle picker = Part("<select id=s></select>", "s", PseudoElementKind.Picker)!;
        Assert.Equal("fixed", picker.GetPropertyValue("position"));
        Assert.Equal("auto", picker.GetPropertyValue("overflow-x"));
        ComputedStyle mark = Part("<select><option id=o>a</option><option id=p>b</option></select>", "p", PseudoElementKind.Checkmark)!;
        Assert.Equal("hidden", mark.GetPropertyValue("visibility"));
    }
}
