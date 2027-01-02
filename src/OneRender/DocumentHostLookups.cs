using RecursiveAI.OneHtml;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender;

// The host's lookups seen from a document with an address of its own (a base element, or a nested document): relative addresses are made
// absolute against it before the host sees them, which would otherwise resolve them against the page address. Every member of both
// interfaces is passed on, so none falls back to its default and changes what the document shows.
//
// Also the one way the tree and the painter reach the host: with no base address to resolve against, it only keeps back the addresses that
// dangling markup ran into (ResourceAddress.IsDangling), judged by the scheme of `documentBase`.
internal sealed class DocumentHostLookups(string? baseUrl, IImageSource? images, IResourceResolver? resolver, bool nested, string? documentBase = null) : IImageSource, IResourceResolver, Painting.IImageDensity
{
    // Addresses the host chose for img elements. They are the host's own names, not references written in the document, so they go back as
    // they are.
    private HashSet<string>? _chosen;

    // A key the host makes is its own name, so it goes back as it is.
    public string AddressWithModifiers(string address, in UrlRequestModifiers modifiers)
    {
        string asked = Resolve(address);
        string key = images?.AddressWithModifiers(asked, modifiers) ?? asked;
        if (string.Equals(key, asked, StringComparison.Ordinal) && resolver is not null)
        {
            key = resolver.AddressWithModifiers(asked, modifiers);
        }

        Keep(key);
        return key;
    }

    public bool TryGetImage(string address, out ImageInfo image)
    {
        image = default;
        return images is not null && images.TryGetImage(Resolve(address), out image);
    }

    public bool TryGetImage(string address, bool storedOrientation, out ImageInfo image)
    {
        image = default;
        return images is not null && images.TryGetImage(Resolve(address), storedOrientation, out image);
    }

    public bool IsImagePending(string address) => images?.IsImagePending(Resolve(address)) == true;

    public bool TryGetImage(string address, bool storedOrientation, ImageRequestKind kind, out ImageInfo image)
    {
        image = default;
        return images is not null && images.TryGetImage(Resolve(address), storedOrientation, kind, out image);
    }

    public bool IsImagePending(string address, ImageRequestKind kind) => images?.IsImagePending(Resolve(address), kind) == true;

    public bool TryGetImageRatio(string address, ImageRequestKind kind, out double ratio)
    {
        ratio = 0;
        return images is not null && images.TryGetImageRatio(Resolve(address), kind, out ratio);
    }

    public bool TryGetSvg(string address, ImageRequestKind kind, out string? svg)
    {
        svg = null;
        return resolver is not null && resolver.TryGetSvg(Resolve(address), kind, out svg);
    }

    public bool IsSvgPending(string address, ImageRequestKind kind) => resolver?.IsSvgPending(Resolve(address), kind) == true;

    public bool TryGetZeroNaturalDimensions(ReplacedKind kind, ReadOnlySpan<char> source, ImageRequestKind requestKind, out bool width, out bool height)
    {
        width = height = false;
        return resolver is not null && resolver.TryGetZeroNaturalDimensions(kind, Resolve(source), requestKind, out width, out height);
    }

    public bool IsSvgPending(string address) => resolver?.IsSvgPending(Resolve(address)) == true;

    public bool TryGetImageRatio(string address, out double ratio)
    {
        ratio = 0;
        return images is not null && images.TryGetImageRatio(Resolve(address), out ratio);
    }

    // A nested document has no elements or screen of the host's own: its element lookups and the animation clock stay with the page.
    public bool TryGetElementSource(Node element, out string address)
    {
        address = string.Empty;
        if (nested || images is null || !images.TryGetElementSource(element, out address))
        {
            return false;
        }

        // A host takes an element's source from its attributes: what it chose is judged like any other.
        if (ResourceAddress.IsDangling(address, baseUrl ?? documentBase))
        {
            address = "data:,";
        }

        Keep(address);
        return true;
    }

    public double DensityOf(Node element) => !nested && images is Painting.IImageDensity chosen ? chosen.DensityOf(element) : 1;

    public bool IsImagePending(Node element) => !nested && resolver?.IsImagePending(element) == true;

    public bool AllowsEmbeddedResource(Node element, string address)
    {
        string absolute = Resolve(address);
        return (images is null || images.AllowsEmbeddedResource(element, absolute))
            && (resolver is null || ReferenceEquals(resolver, images) || resolver.AllowsEmbeddedResource(element, absolute));
    }

    public bool TryGetCanvas(Node element, out ImageInfo image)
    {
        image = default;
        return !nested && images is not null && images.TryGetCanvas(element, out image);
    }

    public bool TryGetPaintImage(in PaintImageRequest request, out ImageInfo image)
    {
        image = default;
        return !nested && images is not null && images.TryGetPaintImage(in request, out image);
    }

    public bool AdvanceAnimatedImages(double nowMs, bool paused, out double nextMs)
    {
        nextMs = double.PositiveInfinity;
        return !nested && images is not null && images.AdvanceAnimatedImages(nowMs, paused, out nextMs);
    }

    public bool TryGetStillImage(ImageHandle shown, bool first, out ImageHandle still)
    {
        still = shown;
        return images is not null && images.TryGetStillImage(shown, first, out still);
    }

    public void NoteImageVisibility(ReadOnlySpan<int> drawn, ReadOnlySpan<int> inView)
    {
        if (!nested)
        {
            images?.NoteImageVisibility(drawn, inView);
        }
    }

    public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height)
    {
        width = height = 0;
        return resolver is not null && resolver.TryGetNaturalSize(kind, Resolve(source), out width, out height);
    }

    public bool TryGetZeroNaturalDimensions(ReplacedKind kind, ReadOnlySpan<char> source, out bool width, out bool height)
    {
        width = height = false;
        return resolver is not null && resolver.TryGetZeroNaturalDimensions(kind, Resolve(source), out width, out height);
    }

    public bool TryGetNaturalRatio(ReplacedKind kind, ReadOnlySpan<char> source, out double ratio)
    {
        ratio = 0;
        return resolver is not null && resolver.TryGetNaturalRatio(kind, Resolve(source), out ratio);
    }

    public bool TryGetImageAlpha(ReadOnlySpan<char> address, out int width, out int height, out ReadOnlyMemory<byte> alpha)
    {
        width = height = 0;
        alpha = default;
        return resolver is not null && resolver.TryGetImageAlpha(Resolve(address), out width, out height, out alpha);
    }

    public bool TryGetSvg(string address, out string? svg)
    {
        svg = null;
        return resolver is not null && resolver.TryGetSvg(Resolve(address), out svg);
    }

    public bool TryGetDocument(string address, out string? html)
    {
        html = null;
        return resolver is not null && resolver.TryGetDocument(Resolve(address), out html);
    }

    // Only an address that is resolved here has to be told from one the host chose.
    private void Keep(string address)
    {
        if (baseUrl is not null)
        {
            (_chosen ??= new HashSet<string>(StringComparer.Ordinal)).Add(address);
        }
    }

    // A dangling address is asked of the host as one that names nothing.
    private string Resolve(string address) => ResourceAddress.IsDangling(address, baseUrl ?? documentBase) ? "data:,"
        : baseUrl is null || _chosen?.Contains(address) == true ? address : ResourceAddress.Resolve(baseUrl, address);

    // A data: address is its own absolute form: it goes to the host as it came, without a copy of the whole picture.
    private ReadOnlySpan<char> Resolve(ReadOnlySpan<char> address) =>
        address.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || (baseUrl is null && !address.Contains('<')) ? address : Resolve(address.ToString());
}
