using System.Collections.ObjectModel;

namespace PewPewBoomBoom.App.ViewModels;

public static class CollectionSync
{
    /// <summary>
    /// Updates rows in place, so an open menu or a drag survives a refresh. Only real changes touch the collection.
    /// </summary>
    public static void Update<TRow, TItem>(
        ObservableCollection<TRow> rows, IReadOnlyList<TItem> items, Func<TRow, string> rowKey, Func<TItem, string> itemKey, Func<TItem, TRow> create, Action<TRow, TItem> update)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var key = itemKey(items[i]);
            var current = -1;
            for (var j = i; j < rows.Count && current < 0; j++)
            {
                current = rowKey(rows[j]) == key ? j : -1;
            }

            if (current < 0)
            {
                rows.Insert(i, create(items[i]));
            }
            else if (current != i)
            {
                rows.Move(current, i);
            }

            update(rows[i], items[i]);
        }

        while (rows.Count > items.Count)
        {
            rows.RemoveAt(rows.Count - 1);
        }
    }
}
