using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A page made from a string is edited while it has query containers.</summary>
public class ContainerEditTests
{
    private const string Body = "<div id=c style='container-type:inline-size;width:100px'><div id=a></div></div><div id=b></div>";
    private const string Rules = "#a{width:50cqw;height:10px}@container (min-width:150px){#a{height:30px}}";

    [Fact]
    public void AnEditKeepsTheContainerSizes()
    {
        InteractivePage p = Ix.Page(Body, extraStyle: Rules);
        string Value(string property) => p.GetResolvedValue(Ix.Id(p, "a"), property)!;

        p.SetAttribute(Ix.Id(p, "b"), "style", "color:red");
        Assert.Equal("50px", Value("width"));
        Assert.Equal("10px", Value("height"));

        // The container itself grows: its queries and units follow.
        p.SetAttribute(Ix.Id(p, "c"), "style", "container-type:inline-size;width:200px");
        Assert.Equal("100px", Value("width"));
        Assert.Equal("30px", Value("height"));

        p.SetAttribute(Ix.Id(p, "a"), "class", "other");
        Assert.Equal("100px", Value("width"));

        // It stops being a container, and is one again.
        p.SetAttribute(Ix.Id(p, "c"), "style", "width:200px");
        Assert.Equal("10px", Value("height"));
        p.SetAttribute(Ix.Id(p, "c"), "style", "container-type:inline-size;width:300px");
        Assert.Equal("150px", Value("width"));
        Assert.Equal("30px", Value("height"));
    }
}
