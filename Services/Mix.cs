namespace Opal;

internal sealed class Mix
{
    public string Name = "", Source = "", Description = "", Cover = "";
    public bool Edited, Deleted;
    public long Recent;
    public List<string> Keys = new();
    internal static string[] Unique(IEnumerable<string> existing, IEnumerable<string> incoming)
    {
        var seen = existing.ToHashSet();
        return incoming.Where(seen.Add).ToArray();
    }
    public void Append(IEnumerable<string> incoming, bool keep)
    {
        Keys.AddRange(keep ? incoming : Unique(Keys, incoming));
        Edited = true;
    }
    public void Move(int from, int to)
    {
        if (from < 0 || from >= Keys.Count || to < 0 || to >= Keys.Count)
            return;
        string id = Keys[from];
        Keys.RemoveAt(from);
        Keys.Insert(to, id);
        Edited = true;
    }
    // Reorder by position, including repeated IDs, using the same insertion edge
    // as the single-row indicator. Dropping onto the selection is a no-op.
    internal void MoveSelected(RowSelection selected, int from, int to)
    {
        if (!selected.Contains(from) || selected.Count <= 1) { Move(from, to); return; }
        if (to < 0 || to >= Keys.Count || selected.Contains(to)) return;
        var indices = selected.Rows;
        var block = indices.Select(i => Keys[i]).ToArray();
        int insert = to + (from < to ? 1 : 0) - indices.Count(i => i < to);
        int index = 0;
        Keys.RemoveAll(_ => selected.Contains(index++));
        Keys.InsertRange(insert, block);
        Edited = true;
    }
    public static List<Mix> Read(Library db)
    {
        var result = db.Get("mixes", new List<Mix>());
        foreach (var (name, keys) in db.Get("wmpLists", new Dictionary<string, string[]>()))
        {
            var item = result.FirstOrDefault(m => m.Source == name);
            if (item == null)
            {
                string title = name;
                while (result.Any(m => m.Name == title && !m.Deleted))
                    title += " (WMPL)";
                item = new()
                {
                    Source = name,
                    Name = title
                };
                result.Add(item);
            }
            if (!item.Edited && !item.Deleted)
                item.Keys = keys.ToList();
        }
        foreach (var mix in result) mix.Cover = db.LocalAsset(mix.Cover);
        return result;
    }
}
