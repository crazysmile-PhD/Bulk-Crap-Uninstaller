using System;
using System.Collections.Generic;
using System.Drawing;

namespace ModelList;

// Sort once. Each resize partitions the same array by cumulative size. No lists
// of descendants are built or copied while splitting a rectangle.
internal sealed class TreeMapLayout<T> where T : class
{
    private readonly List<Item> _items = [];
    private readonly List<Tile> _tiles = [];
    private readonly record struct Item(T Model, long Size, int Order, double End);
    internal readonly record struct Tile(T Model, Rectangle Bounds);
    internal ReadOnlySpan<Tile> Tiles => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_tiles);

    internal void Clear()
    {
        _items.Clear();
        _tiles.Clear();
    }

    internal void Load(IEnumerable<T> source, Func<T, long> sizeFor)
    {
        Clear();
        foreach (var model in source)
        {
            var size = sizeFor(model);
            if (size > 0) _items.Add(new Item(model, size, _items.Count, 0));
        }
        _items.Sort(static (x, y) => x.Size == y.Size ? x.Order.CompareTo(y.Order) : y.Size.CompareTo(x.Size));
        double total = 0;
        for (var i = 0; i < _items.Count; i++)
        {
            total += _items[i].Size;
            _items[i] = _items[i] with { End = total };
        }
    }

    internal void Arrange(Rectangle area)
    {
        _tiles.Clear();
        if (_items.Count > 0) Split(area, 0, _items.Count);
    }

    internal int HitTest(Point point)
    {
        var tiles = Tiles;
        for (var i = 0; i < tiles.Length; i++)
            if (tiles[i].Bounds.Contains(point)) return i;
        return -1;
    }

    private void Split(Rectangle area, int start, int end)
    {
        if (area.Width < 2 || area.Height < 2) return;
        if (end == start + 1)
        {
            // The gap is neither painted nor clickable.
            _tiles.Add(new Tile(_items[start].Model, area with { Width = area.Width - 1, Height = area.Height - 1 }));
            return;
        }

        var offset = start == 0 ? 0 : _items[start - 1].End;
        var total = _items[end - 1].End - offset;
        if (total <= 0) return;
        var middle = offset + total / 2;
        var lo = start;
        var hi = end - 2;
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_items[mid].End < middle) lo = mid + 1;
            else hi = mid;
        }
        if (lo > start && middle - _items[lo - 1].End < _items[lo].End - middle) lo--;

        var ratio = (_items[lo].End - offset) / total;
        if (area.Width >= area.Height)
        {
            var width = (int)Math.Round(area.Width * ratio);
            Split(area with { Width = width }, start, lo + 1);
            Split(area with { X = area.X + width, Width = area.Width - width }, lo + 1, end);
        }
        else
        {
            var height = (int)Math.Round(area.Height * ratio);
            Split(area with { Height = height }, start, lo + 1);
            Split(area with { Y = area.Y + height, Height = area.Height - height }, lo + 1, end);
        }
    }
}
