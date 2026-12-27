using System;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A <c>style()</c> query whose value holds <c>attr()</c> reads an attribute of the query container, which no selector names.</summary>
public class AttrInStyleQueryTests
{
    [Theory]
    [InlineData("attr(data-k)", "\"on\"")]
    [InlineData("attr(k)", "\"on\"")]
    [InlineData("attr(data-k type(<custom-ident>))", "on")]
    public void A_change_of_the_attribute_restyles_the_descendants(string query, string declared)
    {
        string name = query.Contains("data-k", StringComparison.Ordinal) ? "data-k" : "k";
        var doc = MutableDocument.Parse("<!doctype html><style>#c{--p:" + declared + "} @container style(--p: " + query + "){#t{color:green}}</style>"
            + "<div id=c " + name + "=off><p id=t>x</p></div>");
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        var options = new StyleSourceOptions();
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, options));
        styles.ComputeAll();
        Assert.Equal("rgb(0, 0, 0)", Color(styles));

        foreach ((string value, string color) in new[] { ("on", "rgb(0, 128, 0)"), ("off", "rgb(0, 0, 0)"), ("on", "rgb(0, 128, 0)") })
        {
            doc.GetElementById("c").SetAttribute(name, value);
            styles = styles.Restyle(doc.Commit()).Styles;
            Assert.Equal(color, Color(styles));
        }
    }

    [Theory]
    [InlineData("--p:\"on\"", "attr(data-k)", "on")]
    [InlineData("--p:on", "on", "on")]
    [InlineData("--p:on", "attr(data-k type(<custom-ident>))", "on")]
    public void The_attribute_of_the_container_is_read(string declared, string query, string value)
    {
        var doc = MutableDocument.Parse("<!doctype html><style>#c{" + declared + "} @container style(--p: " + query + "){#t{color:green}}</style><div id=c data-k=" + value + "><p id=t>x</p></div>");
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        Assert.Equal("rgb(0, 128, 0)", Color(DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()))));
        Assert.Equal("rgb(0, 128, 0)", Color(DocumentStyles.Create(snapshot.Document)));
    }

    private static string Color(DocumentStyles styles) => styles.GetStyle(styles.Document.GetElementById("t")).GetComputedValue("color");
}
