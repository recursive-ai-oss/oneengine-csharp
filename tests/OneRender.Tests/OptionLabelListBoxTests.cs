using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>An option with a label shows the label and not its children, in a list box too (HTML Standard section 4.10.10).</summary>
public class OptionLabelListBoxTests
{
    [Fact]
    public void ALabelledOptionIsAsWideAsItsLabel()
    {
        InteractivePage p = Ix.Page("<select size=4 id=a><option label='A long label text'></option></select><select size=4 id=b><option>A long label text</option></select>", 800, 600);
        Assert.Equal(p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Width, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Width);
    }
}
