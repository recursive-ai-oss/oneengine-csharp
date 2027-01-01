using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Style and scroll-state queries of a marker group's rules ask its originating element (CSS Conditional 5 section 5).</summary>
public class ScrollMarkerGroupContainerTests
{
    [Theory]
    [InlineData("@container style(--c: inner) { #s::scroll-marker-group { --t: pass } }")]
    [InlineData("#s { @container style(--c: inner) { &::scroll-marker-group { --t: pass } } }")]
    public void AStyleQueryAsksTheOriginatingElement(string css)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html><style>#s{--c: inner; scroll-marker-group: before}" + css + "</style><div id=s></div>"));
        ComputedStyle group = DocumentStyles.Create(doc).GetPseudoStyle(doc.GetElementById("s"), PseudoElementKind.ScrollMarkerGroup)!;
        Assert.Equal("pass", group.GetPropertyValue("--t"));
    }
}
