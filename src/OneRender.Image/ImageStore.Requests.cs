using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Image;

// A file asked for as a mask is requested differently (CSS Masking: with CORS), so a host that makes that request itself hands the store
// what it got. Those bytes are kept apart from what the byte lookup gives under the same address, and neither stands in for the other.
// Where the host hands over nothing, a mask's file is loaded as any other.
public sealed partial class ImageStore
{
    // By absolute address without a fragment; a null value says the request gave no file.
    private readonly Dictionary<string, byte[]?> _maskFiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _maskByAddress = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _maskStoredByAddress = new(StringComparer.Ordinal);

    /// <summary>
    /// Hands over the encoded file a request of one kind brought. Lookups of that kind for the address then use it, and never the byte
    /// lookup the store was made with; other lookups are not affected. It stays until another call replaces it, through
    /// <see cref="Forget"/> too. Call <c>ImageAvailable()</c> on the page when it is handed over after the address was asked for.
    /// </summary>
    /// <param name="address">The address as written in the document, or its absolute form; a fragment is ignored.</param>
    /// <param name="kind">What the file was requested as: <see cref="ImageRequestKind.Mask"/>.</param>
    /// <param name="file">The bytes, or null when there is no file to use: it failed, was refused, or has not come yet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not <see cref="ImageRequestKind.Mask"/>.</exception>
    public void Add(string address, ImageRequestKind kind, byte[]? file)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (kind != ImageRequestKind.Mask)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        string key = MaskAddress(address);
        lock (_gate)
        {
            if (_maskFiles.TryGetValue(key, out byte[]? held) && ReferenceEquals(held, file))
            {
                return;
            }

            _maskFiles[key] = file;
        }

        _embedded.Clear();
        ForgetIn(_maskByAddress, address, FileAddress(address));
        ForgetIn(_maskStoredByAddress, address, FileAddress(address));
        Report();
    }

    private string MaskAddress(string address)
    {
        int hash = address.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? -1 : address.IndexOf('#', StringComparison.Ordinal);
        return ResourceAddress.Resolve(_baseUrl, hash < 0 ? address : address[..hash]);
    }

    private bool TryGetSupplied(string address, ImageRequestKind kind, out byte[]? file)
    {
        file = null;
        if (kind != ImageRequestKind.Mask)
        {
            return false;
        }

        lock (_gate)
        {
            return _maskFiles.Count > 0 && _maskFiles.TryGetValue(MaskAddress(address), out file);
        }
    }

    bool IImageSource.TryGetImage(string address, bool storedOrientation, ImageRequestKind kind, out ImageInfo image)
    {
        image = default;
        int index = Lookup(address, storedOrientation, kind);
        lock (_gate)
        {
            return TryDescribe(index, out image);
        }
    }

    bool IImageSource.TryGetImageRatio(string address, ImageRequestKind kind, out double ratio)
    {
        ratio = 0;
        if (!((IImageSource)this).TryGetImage(address, false, kind, out ImageInfo info) || GetSvg(info.Handle) is not { RatioOnly: true, Height: > 0 } svg)
        {
            return false;
        }

        ratio = svg.Width / svg.Height;
        return true;
    }

    bool IResourceResolver.TryGetZeroNaturalDimensions(ReplacedKind kind, ReadOnlySpan<char> source, ImageRequestKind requestKind, out bool width, out bool height)
    {
        width = height = false;
        return kind == ReplacedKind.Image && !source.IsEmpty && ((IImageSource)this).TryGetImage(source.ToString(), false, requestKind, out ImageInfo info)
            && HasZeroDimensions(info, out width, out height);
    }

    bool IResourceResolver.TryGetSvg(string address, ImageRequestKind kind, out string? svg) =>
        TryGetSupplied(address, kind, out byte[]? file) ? TryReadSvg(file, out svg) : TryGetSvg(address, out svg);
}
