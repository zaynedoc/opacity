namespace Opal;

// An entry's position matters. Two copies of the same recording in a playlist
// must be independently selectable and retain their displayed order.
internal sealed class RowSelection
{
    readonly SortedSet<int> indices = new();
    int anchor = -1;
    internal int Count => indices.Count;
    internal bool Contains(int i) => indices.Contains(i);
    internal int[] Rows => indices.ToArray();

    internal void Toggle(int i, bool range)
    {
        if (range && anchor >= 0)
        {
            for (int n = Math.Min(i, anchor); n <= Math.Max(i, anchor); n++) indices.Add(n);
            return;
        }
        if (!indices.Remove(i)) indices.Add(i);
        anchor = i;
    }

    internal void All(int count)
    {
        indices.UnionWith(Enumerable.Range(0, count));
        anchor = 0;
    }
}
