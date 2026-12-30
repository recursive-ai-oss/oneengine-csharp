using System.Collections.Generic;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static OneRender.Tests.StructuralEditEqualityTests;

namespace OneRender.Tests;

/// <summary>Ruby parts and white space inserted into a laid-out page give what a build of the same document gives (CSS Ruby 1 section 2.2).</summary>
[Collection("ContainedLayoutSwitch")]
public class RubyInsertionEditTests
{
    // The paragraph, where the new node goes (the element with id i: before it, after it, or as its first child), and what is inserted.
    [Theory]
    [InlineData("a<rb id=i></rb> <rt></rt>b", "after", "span", null)]
    [InlineData("a<rb></rb> <rt id=i></rt>b", "before", "span", null)]
    [InlineData("a<rb></rb> <rt id=i></rt>b", "before", "rb", null)]
    [InlineData("a<rt id=i></rt> <rb></rb>b", "after", "rb", null)]
    [InlineData("a<rbc></rbc> <rt id=i></rt>b", "before", "rbc", null)]
    [InlineData("a<rb id=i></rb> <rt></rt>b", "after", "rt", null)]
    [InlineData("a<rt></rt> <rb id=i></rb>b", "before", "rt", null)]
    [InlineData("a<rb id=i></rb><rb></rb>b", "after", null, " ")]
    [InlineData("a<rbc id=i></rbc><rbc></rbc>b", "after", null, " ")]
    [InlineData("a<rt id=i></rt><rt></rt>b", "after", null, " ")]
    [InlineData("<span id=i>a</span> <rt></rt>b", "after", "rb", null)]
    [InlineData("a<rb></rb> <span id=i>b</span>", "before", "rt", null)]
    [InlineData("a<rb></rb> <rb id=i></rb>b", "before", "rt", null)]
    [InlineData("a<rbc></rbc> <rb id=i></rb>b", "before", "rt", null)]
    [InlineData("a<rt id=i></rt> <rt></rt>b", "after", "rb", null)]
    [InlineData("a <span id=i>b</span> c", "before", "rt", null)] // the first ruby part of the page
    [InlineData("a <span id=i>b</span> c", "after", "ruby", null)]
    public void AnInsertionMatchesAFreshBuild(string paragraph, string where, string? tag, string? text)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{font:16px/1.5 Liberation Serif}</style><body><p>" + paragraph + "</p><p>after</p>");
        InteractivePage p = InteractivePage.Create(md, Options());
        MutableNode at = Find(md, "i");
        MutableNode made = tag is null ? md.CreateTextNode(text!) : md.CreateElement(tag);
        at.Parent.InsertBefore(made, where == "before" ? at : at.NextSibling);
        p.Flush();
        AssertSameAsFresh(p, md, paragraph);
    }
}
