using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ModelList;

internal sealed class RowProjection<T> where T : class
{
    private readonly Dictionary<T, int> _positions = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<T> _checked = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ModelColumn<T>, HashSet<string>> _filters = [];

    internal IReadOnlyList<T> Source { get; private set; } = [];
    internal IReadOnlyList<T> Visible { get; private set; } = [];
    internal IReadOnlyCollection<T> Checked => _checked;
    internal bool DependsOnValues => Filter != null || _filters.Count != 0 || Primary != null;
    internal bool UsesColumn(ModelColumn<T> column) =>
        column == Primary || column == Secondary || _filters.ContainsKey(column);
    internal Func<T, bool>? Filter { get; set; }
    internal Func<bool>? FilterIsValid { get; set; }
    internal ModelColumn<T>? Primary { get; set; }
    internal ModelColumn<T>? Secondary { get; set; }
    internal SortOrder Direction { get; set; } = SortOrder.Ascending;

    internal void Replace(IEnumerable<T> rows, bool preserveChecks)
    {
        Source = rows.Distinct<T>(ReferenceEqualityComparer.Instance).ToList();
        if (!preserveChecks) _checked.Clear();
    }

    internal void Rebuild()
    {
        IEnumerable<T> query = Source;
        if (Filter != null) query = query.Where(Filter);
        foreach (var (column, allowed) in _filters)
            query = query.Where(row => allowed.Contains(column.TextFor(row)));

        if (Primary is { } sort && Direction != SortOrder.None)
        {
            var ordered = Direction == SortOrder.Descending
                ? query.OrderByDescending(sort.SortValue)
                : query.OrderBy(sort.SortValue);
            query = Secondary is { } next && next != sort ? ordered.ThenBy(next.SortValue) : ordered;
        }

        var results = query as IReadOnlyList<T> ?? query.ToList();
        // A later row can invalidate the pass (e.g. a regex timeout).
        Visible = FilterIsValid?.Invoke() == false ? [] : results;
        _positions.Clear();
        for (var i = 0; i < Visible.Count; i++) _positions.Add(Visible[i], i);
        _checked.RemoveWhere(row => !_positions.ContainsKey(row));
    }

    internal int IndexOf(T row) => _positions.GetValueOrDefault(row, -1);
    internal bool IsChecked(T row) => _checked.Contains(row);
    internal bool Toggle(T row) => _positions.ContainsKey(row) && (_checked.Remove(row) || _checked.Add(row));

    internal void SetChecks(IEnumerable<T> rows)
    {
        var newChecks = new HashSet<T>(rows.Where(_positions.ContainsKey), ReferenceEqualityComparer.Instance);
        _checked.Clear();
        _checked.UnionWith(newChecks);
    }

    internal void SetFilter(ModelColumn<T> column, HashSet<string>? allowed)
    {
        if (allowed == null) _filters.Remove(column);
        else _filters[column] = allowed;
    }

    internal IReadOnlySet<string>? GetFilter(ModelColumn<T> column) => _filters.GetValueOrDefault(column);

    internal void Move(IEnumerable<T> selection, int insertion)
    {
        var moving = new HashSet<T>(selection, ReferenceEqualityComparer.Instance);
        var kept = new List<T>(Source.Count);
        var picked = new List<T>(moving.Count);
        var target = 0;
        for (var i = 0; i < Source.Count; i++)
        {
            if (moving.Contains(Source[i])) picked.Add(Source[i]);
            else
            {
                kept.Add(Source[i]);
                if (i < insertion) target++;
            }
        }
        kept.InsertRange(target, picked);
        Primary = null;
        Source = kept;
    }
}
