using System;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneRender.Tree;

// CSS may name a filter, clip path or mask in another SVG file (url(file.svg#id)). The file is read like one that a use element names:
// from the host's lookup, from the page's own origin only and within the same limits.
public sealed partial class HtmlFrontEnd
{
    // The waiter that stands for boxes that refer to a file, which are repainted and not restyled when it arrives.
    private const int ReferenceWaiter = -1;

    private readonly Dictionary<(string Url, ImageRequestKind Kind), SvgReferenceFile> _referenceFiles = [];

    // Made once: a delegate made at every build would be an allocation on the rebuild path.
    private Func<string, ImageRequestKind, SvgReferenceFile?>? _referencedSvg;

    private Func<string, ImageRequestKind, string?>? _pendingSvgFile;

    // The address of the file url names, when ReferencedSvg found none and the host says it is still on its way.
    private string? PendingSvgFile(string url, ImageRequestKind kind)
    {
        int hash = url.IndexOf('#', StringComparison.Ordinal);
        return hash > 0 && _tree.Lookups is { } resolver && SpriteAddress(url[..hash]) is { } address && _spriteMissing.Contains((address, kind))
            && (kind == ImageRequestKind.Default ? resolver.IsSvgPending(address) : resolver.IsSvgPending(address, kind)) ? address : null;
    }

    /// <summary>The definitions of the file that <paramref name="url"/> names before its <c>#</c>, or null when there is no such file.</summary>
    internal SvgReferenceFile? ReferencedSvg(string url, ImageRequestKind kind)
    {
        if (_referenceFiles.TryGetValue((url, kind), out SvgReferenceFile? known))
        {
            return known;
        }

        int hash = url.IndexOf('#', StringComparison.Ordinal);
        if (hash <= 0 || ResourceAddress.IsDangling(url, _tree.DocumentBaseUrl) || _tree.Lookups is not { } resolver || SpriteAddress(url[..hash]) is not { } address
            || SpriteFile(resolver, address, ReferenceWaiter, kind) is not { } file)
        {
            return null;
        }

        var read = new SvgReferenceFile();
        SvgClipDefs.Collect(file.Root, read.ClipPaths, _svgText, read.SvgDefs);
        SvgFilterDefs.Collect(file.Root, read.FilterDefs, _svgText, default, default, false);
        return _referenceFiles[(url, kind)] = read;
    }
}
