using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Whether anything hides part of an element (Intersection Observer's visibility).</summary>
public class OcclusionTests
{
    private const string Target = "<div id=t style='width:100px;height:100px;background:green'></div>";

    [Theory]
    [InlineData(Target, true)]
    [InlineData(Target + "<div style='width:100px;height:100px;background:blue'></div>", true)]
    [InlineData(Target + "<div style='width:100px;height:100px;background:blue;margin-top:-10px'></div>", false)]
    [InlineData(Target + "<div style='width:100px;height:100px;background:blue;margin-top:-10px;opacity:0'></div>", true)]
    [InlineData(Target + "<div style='width:100px;height:100px;background:blue;margin-top:-10px;pointer-events:none'></div>", false)]
    [InlineData(Target + "<iframe style='margin-top:-10px;border:0'></iframe>", false)]
    [InlineData("<div style='position:absolute;left:0;top:0;width:100px;height:100px;background:blue;z-index:-1'></div>" + Target, true)]
    [InlineData("<div style='opacity:0.99'>" + Target + "</div>", false)]
    [InlineData("<div style='filter:grayscale(50%)'>" + Target + "</div>", false)]
    [InlineData("<div style='transform:translate(5px,5px) scale(2)'>" + Target + "</div>", true)]
    [InlineData("<div style='transform:rotate(3deg)'>" + Target + "</div>", false)]
    [InlineData("<div style='transform:scale(.5)'>" + Target + "</div>", false)]
    [InlineData(Target + "<div style='position:absolute;left:200px;top:0;width:10px;height:10px;box-shadow:-150px 20px black'></div>", false)]
    [InlineData("<div style='font-size:24px'>This is the <span id=t>target</span>.</div><div style='font-size:24px'>This is the occluder.</div>", true)]
    [InlineData("<div style='font-size:24px'>This is the <span id=t>target</span>.</div><div style='font-size:24px;margin-top:-10px'>This is the occluder.</div>", false)]
    [InlineData("<div id=t style='position:relative'><div style='position:relative;width:100px;height:100px'></div></div>", true)]
    [InlineData("<div>Target: <input id=t></div>", true)]
    [InlineData("<iframe id=t></iframe>", true)]
    [InlineData("<div id=t style='width:100px;height:100px'>text</div>", true)]
    [InlineData(Target + "<svg style='position:absolute;left:150px;top:150px;width:100px;height:100px;overflow:visible'></svg>", true)]
    [InlineData(Target + "<svg style='position:absolute;left:150px;top:150px;width:100px;height:100px;overflow:visible'><rect width='10' height='10'/></svg>", true)]
    [InlineData(Target + "<svg style='position:absolute;left:150px;top:150px;width:100px;height:100px;overflow:visible'><rect x='-100' y='-100' width='10' height='10'/></svg>", false)]
    [InlineData(Target + "<svg style='position:absolute;left:150px;top:150px;width:100px;height:100px;overflow:visible'><rect width='10' height='10' style='filter:drop-shadow(-140px -140px red)'/></svg>", false)]
    // Unused definitions and unfiltered content reach no further than the shapes, which here only touch the target's corner.
    [InlineData(Target + "<svg style='position:absolute;left:100px;top:100px;width:100px;height:100px;overflow:visible'><defs><filter id='b'><feGaussianBlur stdDeviation='30'/></filter></defs><rect width='100' height='100'/></svg>", true)]
    [InlineData(Target + "<svg style='position:absolute;left:100px;top:100px;width:100px;height:100px;overflow:visible'><defs><filter id='b'><feGaussianBlur stdDeviation='30'/></filter></defs><rect width='100' height='100' style='filter:url(#b)'/></svg>", false)]
    [InlineData(Target + "<svg style='position:absolute;left:150px;top:150px;width:100px;height:100px;overflow:visible'><foreignObject width='10' height='10'><div style='width:10px;height:10px;background:blue'></div></foreignObject></svg>", true)]
    [InlineData(Target + "<svg style='position:absolute;left:150px;top:150px;width:100px;height:100px;overflow:visible'><rect x='10' width='10' height='10' fill='none' stroke='red' stroke-width='100'/></svg>", false)]
    [InlineData("<style>body{transform-style:preserve-3d}div{position:absolute;width:100px;height:100px;background:red}</style><div style='transform:translateZ(-10px) rotateY(30deg)'></div><div id=t></div>", false)]
    [InlineData("<style>body{transform-style:preserve-3d}div{position:absolute;width:100px;height:100px;background:red}</style><div style='transform:translateZ(-10px) rotateY(10deg)'></div><div id=t></div>", true)]
    public void ElementIsUnobstructed(string body, bool expected)
    {
        InteractivePage p = Ix.Page(body);
        Assert.Equal(expected, p.Layout.IsPaintUnobstructed(Ix.Id(p, "t")));
    }
}
