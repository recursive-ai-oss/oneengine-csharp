using System;

namespace RecursiveAI.OneEngine;

/// <summary>What a later stage still has to do for a node. Each stage clears only its own bits.</summary>
[Flags]
public enum Dirt : uint
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The node's computed style is out of date.</summary>
    Style = 1,

    /// <summary>The style of the node and everything below it is out of date.</summary>
    StyleSubtree = 2,

    /// <summary>The boxes generated for the node and its children must be made again.</summary>
    Boxes = 4,

    /// <summary>An input of the node's layout changed.</summary>
    Layout = 8,

    /// <summary>The node must be painted again; its geometry stands.</summary>
    Paint = 16,

    /// <summary>The node's accessibility data is out of date.</summary>
    Accessibility = 32,
}
