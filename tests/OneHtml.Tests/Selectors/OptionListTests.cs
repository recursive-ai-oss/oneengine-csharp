using System.Linq;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>The select element's list of options (HTML 4.10.7): wrappers count, a datalist, hr, option or second optgroup cuts off.</summary>
public class OptionListTests
{
    [Fact]
    public void SelectedAndDisabledOptionsAreFoundThroughWrappers()
    {
        var d = MutableDocument.Parse("<select><div id=w></div></select>");
        MutableNode wrapper = d.DocumentElement.QuerySelector("#w");
        MutableNode group = d.CreateElement("optgroup");
        group.SetAttribute("disabled", "");
        MutableNode inner = d.CreateElement("div");
        MutableNode off = d.CreateElement("option");
        off.SetAttribute("id", "off");
        inner.AppendChild(off);
        group.AppendChild(inner);
        wrapper.AppendChild(group);
        MutableNode on = d.CreateElement("option");
        on.SetAttribute("id", "on");
        wrapper.AppendChild(on);

        Assert.Equal("off", d.DocumentElement.QuerySelector("option:disabled").GetAttribute("id"));
        Assert.Equal("on", d.DocumentElement.QuerySelector("option:checked").GetAttribute("id"));
    }

    [Fact]
    public void AWrappedOptionCanBeThePlaceholderButAGroupedOneCannot()
    {
        var d = MutableDocument.Parse("<select id=w required></select><select id=g required><optgroup><option value=''>g</option></optgroup></select>");
        MutableNode wrapper = d.CreateElement("div");
        MutableNode option = d.CreateElement("option");
        option.SetAttribute("value", "");
        wrapper.AppendChild(option);
        d.DocumentElement.QuerySelector("#w").AppendChild(wrapper);

        Assert.Equal("w", d.DocumentElement.QuerySelector("select:invalid").GetAttribute("id"));
        Assert.Equal("g", d.DocumentElement.QuerySelector("select:valid").GetAttribute("id"));
    }
}
