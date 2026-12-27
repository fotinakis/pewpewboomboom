namespace PewPewBoomBoom.Core;

/// <summary>The one rule for reordering, so what the screen shows is what the settings become.</summary>
public static class ListOrder
{
    /// <summary>Moves an item in front of another, or to the end when <paramref name="beforeId"/> is null or unknown.</summary>
    /// <returns>The same list when there is nothing to move.</returns>
    public static IReadOnlyList<T> Move<T>(IReadOnlyList<T> items, Func<T, string> id, string movedId, string? beforeId)
    {
        var moved = items.Where(i => id(i) == movedId).ToList();
        if (movedId == beforeId || moved.Count == 0)
        {
            return items;
        }

        var others = items.Where(i => id(i) != movedId).ToList();
        var index = others.FindIndex(i => id(i) == beforeId);
        others.InsertRange(index < 0 ? others.Count : index, moved);
        return others;
    }
}
