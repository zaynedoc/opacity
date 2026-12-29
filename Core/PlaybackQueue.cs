namespace Opal;

// The decoder owns only its prepared items. Preserve each occurrence, including
// duplicates and user reordering, throughout jumps and repeat-list wraparound.
internal sealed class PlaybackQueue<T> where T : class
{
    public List<T> Upcoming { get; set; } = [];
    public List<T> Past { get; private set; } = [];
    List<T> original = [];

    public void Reset(IEnumerable<T> before, IEnumerable<T> after, bool shuffle)
    {
        Past = before.ToList();
        Upcoming = after.ToList();
        original.Clear();
        if (shuffle) Shuffle();
    }

    public T StartShuffled(T[] available)
    {
        if (available.Length == 0) throw new ArgumentException("Empty collection");
        var order = available.ToArray();
        Random.Shared.Shuffle(order);
        if (order.SequenceEqual(available))
        {
            int other = Array.FindIndex(order, track => track != order[0]);
            if (other > 0) (order[0], order[other]) = (order[other], order[0]);
        }
        Reset([], order.Skip(1), false);
        original = available.ToList();
        return order[0];
    }

    public T? Peek(T? current, bool repeat) =>
        Upcoming.Count > 0 ? Upcoming[0] : repeat ? Past.FirstOrDefault() ?? current : null;

    public T? Advance(T? current, bool repeat)
    {
        if (Peek(current, repeat) is not T next) return null;
        if (current != null) Past.Add(current);
        if (Upcoming.Count == 0) (Upcoming, Past) = (Past, Upcoming);
        Upcoming.RemoveAt(0);
        return next;
    }

    public T Jump(T? current, int index)
    {
        var next = Upcoming[index];
        if (current != null) Past.Add(current);
        Past.AddRange(Upcoming.Take(index));
        Upcoming.RemoveRange(0, index + 1);
        return next;
    }

    public T? Previous(T? current, bool repeat)
    {
        if (Past.Count == 0 && (!repeat || Upcoming.Count == 0)) return current;
        if (current != null) Upcoming.Insert(0, current);
        if (Past.Count == 0) (Upcoming, Past) = (Past, Upcoming);
        var previous = Past[^1];
        Past.RemoveAt(Past.Count - 1);
        return previous;
    }

    public void Shuffle()
    {
        original = Upcoming.ToList();
        Upcoming = Upcoming.OrderBy(_ => Random.Shared.Next()).ToList();
    }

    public void RestoreOrder()
    {
        // IndexOf grouped repeated tracks together and scanned the list for every row.
        // Consume one remaining occurrence at a time, preserving later additions.
        var left = Upcoming.CountBy(x => x).ToDictionary();
        var restored = new List<T>(Upcoming.Count);
        void Take(T track)
        {
            if (left.GetValueOrDefault(track) == 0) return;
            restored.Add(track);
            left[track]--;
        }
        foreach (var item in original) Take(item);
        foreach (var item in Upcoming) Take(item);
        Upcoming = restored;
        original.Clear();
    }

    public void Rebind(Func<T, T> resolve)
    {
        foreach (var list in new[] { Past, Upcoming, original })
            for (int i = 0; i < list.Count; i++) list[i] = resolve(list[i]);
    }
}
