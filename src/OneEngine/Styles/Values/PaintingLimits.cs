using System;
using System.Collections.Generic;
using System.Threading;
namespace OneRender.Painting;

/// <summary>
/// The hard limits of a display list. Every one is checked before the storage it guards grows, so hostile input fails
/// with a <see cref="DisplayListLimitException"/> instead of exhausting memory.
/// </summary>
public static class DisplayListLimits
{
    /// <summary>Items in one list, structural pushes and pops included.</summary>
    public const int MaxItems = 1 << 20;

    /// <summary>Nesting depth of open clips, transforms, groups and tags together.</summary>
    public const int MaxNestingDepth = 256;

    /// <summary>Verbs in one path.</summary>
    public const int MaxPathVerbsPerPath = 1 << 20;

    /// <summary>Path verbs over all paths of a list.</summary>
    public const int MaxPathVerbs = 1 << 23;

    /// <summary>Glyphs over all glyph runs of a list.</summary>
    public const int MaxGlyphs = 1 << 22;

    /// <summary>UTF-16 code units of source text over all glyph runs of a list.</summary>
    public const int MaxTextChars = 1 << 23;

    /// <summary>Stops of one gradient.</summary>
    public const int MaxStopsPerGradient = 1024;

    /// <summary>Gradients in a list.</summary>
    public const int MaxGradients = 1 << 18;

    /// <summary>Distinct font faces referenced by one list.</summary>
    public const int MaxFaces = 4096;

    /// <summary>Strings (alternative texts, link targets, languages) in one list.</summary>
    public const int MaxStrings = 1 << 20;

    /// <summary>The most picture handles one <see cref="ItemKind.SvgImage"/> item carries.</summary>
    public const int MaxSvgImages = 1024;

    /// <summary>The most picture handles the <see cref="ItemKind.SvgImage"/> items of one list carry together.</summary>
    public const int MaxSvgImageHandles = 1 << 20;

    /// <summary>
    /// Background tiles of gradients and tiles of repeated <c>border-image</c> edges a <c>Painter</c> draws one by one in one paint,
    /// over all boxes (the whole document when its pages are painted; a gradient
    /// piece of a <c>border-image</c> edge with more than 128 pieces counts as thirty-two). Past it a gradient layer is filled with its average colour, a
    /// <c>border-image</c> edge is stretched, and a diagnostic says so. A gradient layer is also filled with its average colour when the list has
    /// no room for another gradient (<see cref="MaxGradients"/>), which gradient tiles reach first.
    /// </summary>
    public const int MaxTileFills = 1 << 19;

    /// <summary>Rectangles a <c>DamageRegion</c> keeps before it merges them all into one.</summary>
    public const int MaxDamageRects = 16;
}

/// <summary>A display list was asked to hold more than a documented limit.</summary>
public sealed class DisplayListLimitException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    public DisplayListLimitException()
    {
    }

    /// <summary>Creates the exception with a message naming the limit.</summary>
    /// <param name="message">What was exceeded.</param>
    public DisplayListLimitException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    /// <param name="message">What was exceeded.</param>
    /// <param name="innerException">The cause.</param>
    public DisplayListLimitException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A display list was built wrongly: unbalanced pushes and pops, a duplicate or zero id, or a value that is not finite.</summary>
public sealed class DisplayListException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    public DisplayListException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What is wrong.</param>
    public DisplayListException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public DisplayListException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
