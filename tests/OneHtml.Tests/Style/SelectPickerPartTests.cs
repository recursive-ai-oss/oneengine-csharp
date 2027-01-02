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

    [Fact]
    public void A_select_with_base_appearance_and_what_is_in_it_take_the_fonts_and_colour_of_the_page()
    {
        Document doc = Document.Parse("<style>body{font:20px serif;color:rgb(0, 128, 0)}select{appearance:base-select}</style><select id=s><option id=o>a</option></select><select id=d disabled></select><select id=n style=appearance:auto></select>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        foreach (string id in new[] { "s", "o" })
        {
            ComputedStyle style = styles.GetStyle(doc.GetElementById(id));
            Assert.Equal("20px", style.GetPropertyValue("font-size"));
            Assert.Equal("rgb(0, 128, 0)", style.GetPropertyValue("color"));
        }

        Assert.Equal("inline-flex", styles.GetStyle(doc.GetElementById("s")).GetPropertyValue("display"));
        Assert.NotEqual("rgb(0, 128, 0)", styles.GetStyle(doc.GetElementById("d")).GetPropertyValue("color"));
        Assert.NotEqual("20px", styles.GetStyle(doc.GetElementById("n")).GetPropertyValue("font-size"));
    }

    [Fact]
    public void A_select_with_base_appearance_pads_logically_and_is_tinted_under_the_pointer()
    {
        Document doc = Document.Parse("<style>select{appearance:base-select;color:rgb(0, 0, 0)}</style><select id=s style=writing-mode:vertical-rl><option>a</option></select>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node select = doc.GetElementById("s");
        ComputedStyle idle = styles.GetStyle(select);
        Assert.Equal(idle.GetPropertyValue("padding-right"), idle.GetPropertyValue("padding-left"));
        Assert.NotEqual(idle.GetPropertyValue("padding-top"), idle.GetPropertyValue("padding-left"));
        string Background(StyleContext state) =>
            DocumentStyles.Create(doc, state).GetStyle(select).GetPropertyValue("background-color");
        string hover = Background(new StyleContext { Hover = select });
        string active = Background(new StyleContext { Hover = select, Active = select });
        Assert.NotEqual(idle.GetPropertyValue("background-color"), hover);
        Assert.NotEqual(hover, active);
    }

    [Fact]
    public void The_options_of_a_select_with_base_appearance_are_flex_rows_and_those_of_a_select_inside_it_are_not()
    {
        Document doc = Document.Parse("<style>.c,.c::picker(select){appearance:base-select}</style><select class=c><optgroup><option id=o>a</option></optgroup><option id=h hidden>b</option></select>"
            + "<select class=c><selectedcontent><option id=copy>a</option></selectedcontent></select><select style=appearance:base-select><option id=nopicker>a</option></select><select><option id=plain>a</option></select>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        string Display(string id) => styles.GetStyle(doc.GetElementById(id)).GetPropertyValue("display");
        Assert.Equal("flex", Display("o"));
        Assert.Equal("none", Display("h"));
        Assert.Equal("block", Display("nopicker"));
        Assert.Equal("block", Display("plain"));
    }

    [Fact]
    public void An_option_with_base_appearance_is_tinted_under_the_pointer_and_faded_when_disabled()
    {
        Document doc = Document.Parse("<style>select,select::picker(select){appearance:base-select}</style><select><option id=a>a</option><option id=b disabled>b</option></select>");
        DocumentStyles idle = DocumentStyles.Create(doc);
        Node a = doc.GetElementById("a"), b = doc.GetElementById("b");
        Node select = a.Parent;
        Assert.Equal("color-mix(currentcolor 10%, transparent)", idle.WithContext(StyleContext.Default.WithHover(select)).GetStyle(select).GetPropertyValue("background-color"));
        Assert.Equal("transparent", idle.GetStyle(a).GetPropertyValue("background-color"));
        Assert.Equal("color-mix(currentcolor 50%, transparent)", idle.GetStyle(b).GetPropertyValue("color"));
        Assert.Equal("color-mix(currentcolor 10%, transparent)", idle.WithContext(StyleContext.Default.WithHover(a)).GetStyle(a).GetPropertyValue("background-color"));
        Assert.Equal("transparent", idle.WithContext(StyleContext.Default.WithHover(b)).GetStyle(b).GetPropertyValue("background-color"));
    }
}
