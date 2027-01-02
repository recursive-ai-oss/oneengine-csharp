using System.Collections.Generic;
using OneRender.Layout;
using OneRender.Tree;

namespace OneRender.Painting;

public sealed partial class Painter
{
    // What the image source answered for each address the list was painted with. An image that arrives or is replaced can sit behind a box
    // that did not change (a background, a list marker), which a patch of the changed boxes would miss.
    private const int MaxAsked = 4096;
    private readonly Dictionary<(string Address, bool Stored, ImageRequestKind Kind), ImageInfo> _asked = [];
    private bool _askedOverflow;

    // The addresses something other than a replaced box's own picture asked for. Where those were drawn is not recorded.
    private readonly HashSet<(string Address, bool Stored, ImageRequestKind Kind)> _askedElsewhere = [];

    // The addresses that changed in the call that is running.
    private readonly HashSet<string> _arrived = new(System.StringComparer.Ordinal);

    // What the host said is still loading: an image address (File null), or an SVG file a clip path or mask names, of the tree that asked.
    // An answer that changes to "not pending" is an arrival even when the lookup's answer stays "nothing", as for a load that failed.
    // Cleared with the list of what was asked, and no longer than it.
    private readonly HashSet<(string Address, StyledTree? File, ImageRequestKind Kind)> _pending = [];

    // Whether an image that was not supplied is on its way; noted so that the change is seen.
    // What the lookups made while a box's layers are painted are for.
    private ImageRequestKind _requestKind;

    private bool NotePendingImage(string address) =>
        _images is not null && !ResourceAddress.IsDangling(address, null) && IsPending(_images, address, _requestKind) && NotePending(address, null, _requestKind);

    private static bool IsPending(IImageSource images, string address, ImageRequestKind kind) =>
        kind == ImageRequestKind.Default ? images.IsImagePending(address) : images.IsImagePending(address, kind);

    private static bool Lookup(IImageSource images, string address, bool stored, ImageRequestKind kind, out ImageInfo info) =>
        kind == ImageRequestKind.Default ? images.TryGetImage(address, stored, out info) : images.TryGetImage(address, stored, kind, out info);

    // The same for the SVG file a url(file.svg#id) names, after a lookup that found none.
    private bool NotePendingSvg(StyledTree? tree, string url, ImageRequestKind kind = ImageRequestKind.Default) =>
        tree?.PendingSvgFile?.Invoke(url, kind) is { } address && NotePending(address, tree, kind);

    private bool NotePending(string address, StyledTree? file, ImageRequestKind kind)
    {
        if (_pending.Count < MaxAsked || _pending.Contains((address, file, kind)))
        {
            _pending.Add((address, file, kind));
        }
        else
        {
            _askedOverflow = true;
        }

        return true;
    }

    private bool PendingMoved(IImageSource? images)
    {
        foreach ((string address, StyledTree? file, ImageRequestKind kind) in _pending)
        {
            bool still = file is null ? images is not null && IsPending(images, address, kind)
                : file.Lookups is { } lookups && (kind == ImageRequestKind.Default ? lookups.IsSvgPending(address) : lookups.IsSvgPending(address, kind));
            if (!still)
            {
                return true;
            }
        }

        return false;
    }

    private void ForgetAsked()
    {
        _asked.Clear();
        _askedElsewhere.Clear();
        _pending.Clear();
        _askedOverflow = false;
    }

    private void NoteAsked(string address, bool stored, in ImageInfo answer, bool ownPicture)
    {
        // What is noted here is asked of the host again as it stands.
        if (ResourceAddress.IsDangling(address, null))
        {
            return;
        }

        if (_asked.Count < MaxAsked || _asked.ContainsKey((address, stored, _requestKind)))
        {
            _asked[(address, stored, _requestKind)] = answer;
            if (!ownPicture)
            {
                _askedElsewhere.Add((address, stored, _requestKind));
            }
        }
        else
        {
            _askedOverflow = true;
        }
    }

    // The frames an animated image moved between, old handle to new, for the call that is running.
    private readonly Dictionary<int, ImageHandle> _frameSwaps = [];
    private readonly List<((string Address, bool Stored, ImageRequestKind Kind) Key, ImageInfo Info)> _frameAsked = [];

    /// <summary>
    /// Writes the new frame of each animated image over the old one in the retained list (CSS Images 3 §5: the picture's size stays, so nothing else does). Each
    /// frame has a handle of its own, so this is all a full paint would change for them. False when that cannot be told; the caller paints in full.
    /// </summary>
    internal bool TrySwapImageFrames(RetainedDisplayList retained, IImageSource? images)
    {
        // Pictures inside frames are no concern here: the patch that follows paints each frame again, or the page is painted in full.
        if (images is null || _askedOverflow || !ReferenceEquals(_journalRetained, retained) || !_journalValid)
        {
            return false;
        }

        _frameSwaps.Clear();
        _frameAsked.Clear();
        foreach (KeyValuePair<(string Address, bool Stored, ImageRequestKind Kind), ImageInfo> asked in _asked)
        {
            // Something that arrived or changed its size is not a frame: ImagesMoved judges it.
            if (Lookup(images, asked.Key.Address, asked.Key.Stored, asked.Key.Kind, out ImageInfo now) && !now.Equals(asked.Value)
                && now.Equals(asked.Value with { Handle = now.Handle }))
            {
                _frameSwaps[asked.Value.Handle.Value] = now.Handle;
                _frameAsked.Add((asked.Key, now));
            }
        }

        if (_frameSwaps.Count == 0)
        {
            return true;
        }

        foreach (((string Address, bool Stored, ImageRequestKind Kind) key, ImageInfo info) in _frameAsked)
        {
            _asked[key] = info;
        }

        DisplayList list = retained.Current;
        for (int i = 0; i < list.Count; i++)
        {
            DisplayItem item = list[i];
            if (item.Kind == ItemKind.SvgImage && item.SvgImageCount > 0)
            {
                SwapSvgFrames(list, in item, retained.Damage);
                continue;
            }

            // A filter's picture cannot be swapped in place: the list is painted again.
            if (item.Kind is ItemKind.PushFilter or ItemKind.BackdropFilter && SwapsFilterPicture(in item))
            {
                _journalValid = false;
                return false;
            }

            if (item.Kind != ItemKind.Image || !_frameSwaps.TryGetValue(item.Image.Value, out ImageHandle next))
            {
                continue;
            }

            ItemId id = item.Id;
            RectF source = item.ImageSource, destination = item.ImageDestination, area = item.ImageTileArea;
            float gapX = item.ImageTileGapX, gapY = item.ImageTileGapY;
            bool tiled = item.IsTiledImage;
            ImageSampling sampling = item.Sampling;
            float zoom = item.ImageZoom;
            list.BeginRewrite(i, 1, retained.Damage);
            if (tiled)
            {
                list.DrawImageTiled(id, next, source, destination, area, gapX, gapY, sampling, zoom);
            }
            else
            {
                list.DrawImage(id, next, source, destination, sampling, zoom);
            }

            if (!list.EndRewrite())
            {
                _journalValid = false;
                return false;
            }
        }

        return true;
    }

    private bool SwapsFilterPicture(in DisplayItem item)
    {
        for (int op = 0; op < item.FilterOpCount; op++)
        {
            int count = item.GetFilterImageCount(op);
            for (int i = 0; i < count; i++)
            {
                if (item.GetFilterImage(op, i) is { } handle && _frameSwaps.ContainsKey(handle.Value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private ImageHandle?[] _svgFrames = new ImageHandle?[4];

    // The same for the animated pictures an inline svg names.
    private void SwapSvgFrames(DisplayList list, in DisplayItem item, DamageRegion damage)
    {
        int count = item.SvgImageCount;
        if (_svgFrames.Length < count)
        {
            _svgFrames = new ImageHandle?[count];
        }

        bool swapped = false;
        for (int i = 0; i < count; i++)
        {
            ImageHandle? image = item.GetSvgImage(i);
            if (image is { } handle && _frameSwaps.TryGetValue(handle.Value, out ImageHandle next))
            {
                image = next;
                swapped = true;
            }

            _svgFrames[i] = image;
        }

        if (swapped)
        {
            list.PatchSvg(item.Id, item.SvgMarkup!, _svgFrames.AsSpan(0, count), damage);
        }
    }

    /// <summary>
    /// Takes the pictures that arrived, changed or went away since the list was painted and are shown only by replaced boxes as their own content
    /// (an <c>img</c>): those boxes are noted for paint, so a patch of the list brings it up to date. False, having noted nothing, when something
    /// else was painted with one of the addresses (a background, a list marker), or when that cannot be told; the caller paints in full.
    /// </summary>
    internal bool TryTakeArrivals(IImageSource? images, FragmentTree fragments, out bool taken)
    {
        taken = false;
        // What waited for a file hides or clips more than one box's picture: paint in full.
        if (_askedOverflow || PendingMoved(images))
        {
            return false;
        }

        _frameAsked.Clear();
        _arrived.Clear();
        foreach (KeyValuePair<(string Address, bool Stored, ImageRequestKind Kind), ImageInfo> asked in _asked)
        {
            ImageInfo now = default;
            if (images is null || !Lookup(images, asked.Key.Address, asked.Key.Stored, asked.Key.Kind, out now))
            {
                now = default;
            }

            if (now.Equals(asked.Value))
            {
                continue;
            }

            if (_askedElsewhere.Contains(asked.Key))
            {
                return false;
            }

            _frameAsked.Add((asked.Key, now));
            _arrived.Add(asked.Key.Address);
        }

        if (_frameAsked.Count == 0)
        {
            return true;
        }

        foreach (((string Address, bool Stored, ImageRequestKind Kind) key, ImageInfo info) in _frameAsked)
        {
            _asked[key] = info;
        }

        BoxTree boxes = fragments.Boxes;
        for (int f = 0; f < fragments.Count; f++)
        {
            if (fragments.IsDead(f) || (FragmentKind)fragments.KindOf(f) != FragmentKind.Box || fragments.BoxOf(f) is not (>= 0 and int b))
            {
                continue;
            }

            Box box = boxes.Make(b);
            if (box.Kind == BoxKind.Replaced && box.Node.ReplacedSource is { } source && _arrived.Contains(source))
            {
                boxes.TouchPicture(b);
            }
        }

        taken = true;
        return true;
    }

    /// <summary>True when the source now answers differently for some address the list was painted with, or when that cannot be told.</summary>
    internal bool ImagesMoved(IImageSource? images)
    {
        // What a document in a frame was told is no matter here: a patch paints every frame again (see ShowsFrames).
        if (_askedOverflow || PendingMoved(images))
        {
            return true;
        }

        foreach (KeyValuePair<(string Address, bool Stored, ImageRequestKind Kind), ImageInfo> asked in _asked)
        {
            ImageInfo now = default;
            if (images is null || !Lookup(images, asked.Key.Address, asked.Key.Stored, asked.Key.Kind, out now))
            {
                now = default;
            }

            if (!now.Equals(asked.Value))
            {
                return true;
            }
        }

        return false;
    }
}
