using System.Collections.Generic;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

public sealed class IntersectionBatchTests
{
    [Fact]
    public void ABatchAnswersAsSingleQuestionsDo()
    {
        InteractivePage p = Ix.Page(
            "<div style='overflow:hidden;width:200px;height:120px;position:relative'>" +
            "<div style='clip-path:inset(10px)'><p id=a style='margin:0;height:60px'>a</p><p id=b style='margin:0;height:100px'><span id=c>c</span></p></div>" +
            "<div id=d style='position:absolute;left:180px;top:10px;width:50px;height:20px'></div></div>" +
            "<div style='position:absolute;top:130px;width:100px;height:40px;contain:paint'><div id=e style='margin-left:80px;width:50px;height:20px'></div></div>" +
            "<div style='transform:translate(20px,200px);overflow:auto;width:50px;height:30px'><div id=f style='width:90px;height:90px'></div></div>" +
            "<div style='overflow:hidden;width:0;height:0'><div id=g style='margin-left:5px;width:10px;height:10px'></div></div>");
        var ids = new[] { "a", "b", "c", "d", "e", "f", "g" };
        List<IntersectionResult> Ask()
        {
            var results = new List<IntersectionResult>();
            foreach (string id in ids)
            {
                p.Layout.ComputeIntersection(Ix.Id(p, id), default(Node), default, default, out IntersectionResult r);
                results.Add(r);
            }

            return results;
        }

        List<IntersectionResult> alone = Ask();
        using (p.Layout.BeginBatch())
        {
            Assert.Equal(alone, Ask());
            Assert.Equal(alone, Ask());
        }

        Assert.False(alone[6].IsIntersecting);
        Assert.True(alone[1].IntersectionRatio is > 0 and < 1);
    }
}
