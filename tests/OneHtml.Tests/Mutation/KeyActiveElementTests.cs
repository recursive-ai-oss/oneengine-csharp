using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

public class KeyActiveElementTests
{
    [Fact]
    public void An_element_held_by_a_key_is_active_and_its_ancestors_are_not()
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><div><button id=b>x</button></div>");
        MutableNode b = d.GetElementById("b"), div = b.Parent;
        d.SetKeyActiveElement(b);
        Assert.Equal(b, d.ActiveElement);
        Assert.Equal(b, d.Root.QuerySelector(":active"));
        Assert.False(div.Matches(":active"));
        d.ActiveElement = b;
        Assert.True(div.Matches(":active"));
        d.SetKeyActiveElement(b);
        Assert.False(div.Matches(":active"));
        d.SetKeyActiveElement(default);
        Assert.True(d.Root.QuerySelector(":active").IsNull);
    }
}
