using System.Numerics;

namespace OneRender.Painting;

public sealed partial class DisplayList
{
    // Draws a finished list again inside the scopes open here, with its ids mixed with a salt: a picture of part of a page shown
    // somewhere else, as a view transition does (CSS View Transitions 1 section 7.7). The items are ordinary items of this list, so
    // a reader of the list needs nothing new.
    // With a map of image handles (a picture taken for another host page), each image item takes the handle the map gives, and one
    // whose handle is not in the map is left out.
    internal void Append(DisplayList source, ulong salt, IReadOnlyDictionary<int, int>? images = null)
    {
        if (source._depth != 0)
        {
            throw new DisplayListException("Only a finished list can be appended.");
        }

        if (_count + source._count > DisplayListLimits.MaxItems
            || (long)_glyphCount + source._glyphCount > DisplayListLimits.MaxGlyphs || (long)_textCount + source._textCount > DisplayListLimits.MaxTextChars
            || _stringCount + source._stringCount > DisplayListLimits.MaxStrings || _gradientCount + source._gradientCount > DisplayListLimits.MaxGradients
            || _verbCount + source._verbCount > DisplayListLimits.MaxPathVerbs)
        {
            throw new DisplayListLimitException("The appended items pass a limit of the list.");
        }

        _requiredMinor = Math.Max(_requiredMinor, source._requiredMinor);
        ReadsAroundRegion |= source.ReadsAroundRegion;
        _spreads |= source._spreads;
        for (int i = 0; i < source._count; i++)
        {
            ItemRecord from = source._items[i];
            ulong id = from.Id == 0 ? 0 : from.Id ^ salt;
            if (from.Id != 0)
            {
                while (id == 0 || Find(id) >= 0)
                {
                    id += 1UL << 32;
                }
            }

            if (IsPop(from.Kind))
            {
                Pop(from.Kind, source._items[from.Match].Kind);
                continue;
            }

            if (IsPush(from.Kind) && _depth >= DisplayListLimits.MaxNestingDepth)
            {
                throw new DisplayListLimitException("Clips, transforms, groups and tags nest at most " + DisplayListLimits.MaxNestingDepth + " deep.");
            }

            // The cap on projections inside one another holds for appended content too.
            if (from.Kind == ItemKind.PushTransform3D && DropsPerspective)
            {
                Matrix4x4 m = new DisplayItem(source, i).Matrix4;
                float w = m.M44 > 0 ? 1 / m.M44 : 0;
                PushTransform(new ItemId(id), new Matrix3x2(m.M11 * w, m.M12 * w, m.M21 * w, m.M22 * w, m.M41 * w, m.M42 * w));
                continue;
            }

            AppendRecord(source, from, id, images);
        }
    }

    // One item that is not a pop, inside the scopes open here; a push opens its scope.
    private void AppendRecord(DisplayList source, ItemRecord from, ulong id, IReadOnlyDictionary<int, int>? images)
    {
        ItemRecord rec = from;
        if (images is not null && rec.Kind == ItemKind.Image)
        {
            if (!images.TryGetValue(rec.A, out int handle))
            {
                return;
            }

            rec.ContentHash = Mix(rec.ContentHash, (ulong)(uint)handle);
            rec.A = handle;
        }

        rec.Id = id;
        rec.Parent = _top;
        rec.Match = -1;
        rec.State = -1;
        _items.Grow(_count + 1);
        Grow(ref _num, _numCount + from.NumN);
        Array.Copy(source._num, from.Num, _num, _numCount, from.NumN);
        rec.Num = _numCount;
        _numCount += from.NumN;
        CopyPayload(source, ref rec);
        Insert(id, _count);
        ref readonly PushState state = ref StateOf(_top);
        rec.CtxHash = state.Ctx;
        _items[_count] = rec;
        if (IsPush(rec.Kind))
        {
            _states.Grow(_stateCount + 1);
            PushState pushed = ComputePush(_count, state);
            _items[_count].State = _stateCount;
            _states[_stateCount++] = pushed;
            _top = _count;
            _depth++;
        }
        else
        {
            SetBounds(ref _items[_count], in state);
        }

        _count++;
    }

    // The items [from, to) of a finished list as a list of their own, inside copies of the scopes named by `ancestors` (outermost first), with
    // the same ids. Tags are left out. A scope opened inside the range closes inside it.
    internal static DisplayList Slice(DisplayList source, ReadOnlySpan<int> ancestors, int from, int to)
    {
        var list = new DisplayList
        {
            SystemFonts = source.SystemFonts,
            PageFonts = source.PageFonts,
            ReadsAroundRegion = source.ReadsAroundRegion,
            _spreads = source._spreads,
            _requiredMinor = source._requiredMinor,
        };
        foreach (int a in ancestors)
        {
            ItemRecord push = source._items[a];
            list.AppendRecord(source, push, push.Id, null);
        }

        for (int i = from; i < to; i++)
        {
            ItemRecord rec = source._items[i];
            if (rec.Kind is ItemKind.BeginTag or ItemKind.EndTag)
            {
                continue;
            }

            if (IsPop(rec.Kind))
            {
                list.Pop(rec.Kind, source._items[rec.Match].Kind);
            }
            else
            {
                list.AppendRecord(source, rec, rec.Id, null);
            }
        }

        for (int k = ancestors.Length - 1; k >= 0; k--)
        {
            ItemRecord push = source._items[ancestors[k]];
            list.Pop(source._items[push.Match].Kind, push.Kind);
        }

        return list;
    }

    // About the memory the items and what they keep take, for a bound on lists that outlive their page.
    internal long ApproximateBytes
    {
        get
        {
            long bytes = (_count * 128L) + (_numCount * 4L) + (_glyphCount * 16L) + (_textCount * 2L) + (_stopCount * 4L) + (_verbCount * 32L);
            for (int i = 0; i < _stringCount; i++)
            {
                bytes += (_strings[i]?.Length ?? 0) * 2L;
            }

            return bytes;
        }
    }

    // What an item keeps outside its record and its numbers: paths, gradients, glyphs, text, strings.
    private void CopyPayload(DisplayList source, ref ItemRecord rec)
    {
        switch (rec.Kind)
        {
            case ItemKind.FillRect:
            case ItemKind.FillRoundedRect:
            case ItemKind.FillPath:
                if ((PaintKind)rec.A != PaintKind.Solid)
                {
                    GradientRecord g = source._gradients[rec.B];
                    Grow(ref _gradients, _gradientCount + 1);
                    Grow(ref _stops, _stopCount + (g.StopCount * 5));
                    Array.Copy(source._stops, g.StopStart, _stops, _stopCount, g.StopCount * 5);
                    g.StopStart = _stopCount;
                    _stopCount += g.StopCount * 5;
                    _gradients[_gradientCount] = g;
                    rec.B = _gradientCount++;
                }

                if (rec.Kind == ItemKind.FillPath)
                {
                    rec.C = CopyPath(source, rec.C);
                }

                break;
            case ItemKind.PushClipPath:
                rec.C = CopyPath(source, rec.C);
                break;
            case ItemKind.GlyphRun:
            case ItemKind.StrokeGlyphRun:
                {
                    int glyphs = rec.C, chars = rec.E;
                    Grow(ref _glyphIds, _glyphCount + glyphs);
                    Grow(ref _glyphX, _glyphCount + glyphs);
                    Grow(ref _glyphY, _glyphCount + glyphs);
                    Grow(ref _glyphClusters, _glyphCount + glyphs);
                    Grow(ref _text, _textCount + chars);
                    Array.Copy(source._glyphIds, rec.B, _glyphIds, _glyphCount, glyphs);
                    Array.Copy(source._glyphX, rec.B, _glyphX, _glyphCount, glyphs);
                    Array.Copy(source._glyphY, rec.B, _glyphY, _glyphCount, glyphs);
                    Array.Copy(source._glyphClusters, rec.B, _glyphClusters, _glyphCount, glyphs);
                    Array.Copy(source._text, rec.D, _text, _textCount, chars);
                    rec.A = FaceIndex(source._faces[rec.A]);
                    rec.B = _glyphCount;
                    rec.D = _textCount;
                    _glyphCount += glyphs;
                    _textCount += chars;
                    break;
                }

            case ItemKind.SvgImage:
                rec.A = StoreString(source._strings[rec.A - 1]);
                if (rec.E > 0)
                {
                    Grow(ref _handles, _handleCount + rec.E);
                    Array.Copy(source._handles, rec.D, _handles, _handleCount, rec.E);
                    rec.D = _handleCount;
                    _handleCount += rec.E;
                }

                break;
            case ItemKind.BeginTag:
                rec.B = rec.B == 0 ? 0 : StoreString(source._strings[rec.B - 1]);
                rec.C = rec.C == 0 ? 0 : StoreString(source._strings[rec.C - 1]);
                rec.D = rec.D == 0 ? 0 : StoreString(source._strings[rec.D - 1]);
                break;
            case ItemKind.PushFilter:
                {
                    // A url() step keeps its markup's string handle among the numbers.
                    int ops = (int)_num[rec.Num + 1];
                    for (int k = 0; k < ops; k++)
                    {
                        int at = rec.Num + 2 + (k * FilterStride);
                        if ((FilterOpKind)(int)_num[at] == FilterOpKind.Url)
                        {
                            _num[at + 1] = StoreString(source._strings[(int)_num[at + 1] - 1]);
                        }
                    }

                    break;
                }
        }
    }

    private int CopyPath(DisplayList source, int path)
    {
        int p = path * 4;
        ReadOnlySpan<byte> verbs = source._verbs.AsSpan(source._paths[p], source._paths[p + 1]);
        ReadOnlySpan<float> coords = source._coords.AsSpan(source._paths[p + 2], source._paths[p + 3]);
        Grow(ref _verbs, _verbCount + verbs.Length);
        Grow(ref _coords, _coordCount + coords.Length);
        Grow(ref _paths, (_pathCount + 1) * 4);
        int q = _pathCount * 4;
        _paths[q] = _verbCount;
        _paths[q + 1] = verbs.Length;
        _paths[q + 2] = _coordCount;
        _paths[q + 3] = coords.Length;
        verbs.CopyTo(_verbs.AsSpan(_verbCount));
        coords.CopyTo(_coords.AsSpan(_coordCount));
        _verbCount += verbs.Length;
        _coordCount += coords.Length;
        return _pathCount++;
    }
}
