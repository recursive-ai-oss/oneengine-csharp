using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Selectors 4 section 8.4: nothing matches :target once the URL names no element.
public class TargetClearedTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClearingTheTargetUnstylesIt(bool askedFromTheStart)
    {
        MutableDocument md = MutableDocument.Parse("<style>p:target{color:lime}</style><p id=a>a</p><p id=b>b</p>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        MutableNode a = md.Root.LastChild.LastChild.FirstChild, b = a.NextSibling;
        foreach (MutableNode target in new[] { askedFromTheStart ? a : b, a, default })
        {
            md.TargetElement = target;
            Assert.Equal(target.Equals(a) && !target.IsNull ? "rgb(0, 255, 0)" : "rgb(0, 0, 0)", p.FlushStylesFor(a).GetStyle(md.Snapshot().ToNode(a)).GetComputedValue("color"));
        }
    }
}
