using System.Runtime.InteropServices;
namespace Opal;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class WmplReader
{
    public static void ReadLive(ImportData data, Action<string> progress)
    {
        object? player = null, items = null;
        static void Release(object? x)
        {
            if (x != null && Marshal.IsComObject(x))
                Marshal.ReleaseComObject(x);
        }
        try
        {
            player = Activator.CreateInstance(Type.GetTypeFromProgID("WMPlayer.OCX") ?? throw new InvalidOperationException("WMPL is unavailable. Import a music folder or the Wrap archive instead."));
            dynamic w = player!;
            items = w.mediaCollection.getAll();
            dynamic list = items;
            int count = list.count;
            var rows = new List<SourceRow>();
            for (int i = 0; i < count; i++)
            {
                if (i % 50 == 0)
                    progress($"Reading WMPL   {i:N0} / {count:N0}");
                dynamic item = list.Item(i);
                try
                {
                    string Get(string name)
                    {
                        try
                        {
                            return ((string?)item.getItemInfo(name) ?? "").Trim();
                        }
                        catch { data.Errors++; return ""; }
                    }
                    if (!Get("MediaType").Equals("audio", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string path = Get("SourceURL");
                    if (path.Length == 0)
                    {
                        data.Errors++;
                        continue;
                    }
                    if (!long.TryParse(Get("UserPlayCount"), out var plays))
                        plays = 0;
                    var row = new SourceRow(path, Get("Title"), Get("Author"), Get("WM/AlbumTitle"), Get("Duration"), plays, Get("WM/AlbumCoverURL"));
                    int n = item.attributeCount;
                    for (int j = 0; j < n; j++)
                    {
                        string attr = item.getAttributeName(j);
                        string value = Get(attr);
                        if (value.Length != 0)
                            row.Tags[attr] = value;
                    }
                    rows.Add(row);
                }
                finally { Release(item); }
            }
            if (rows.Count == 0)
                throw new InvalidDataException("WMPL returned no audio. Previous data has been kept.");
            data.Observe(new Snapshot(DateTimeOffset.UtcNow, rows.ToArray()));
            try
            {
                dynamic col = w.playlistCollection;
                dynamic lists = col.getAll();
                int n = lists.count;
                for (int i = 0; i < n; i++)
                {
                    dynamic pl = lists.Item(i);
                    try
                    {
                        if (col.isDeleted(pl))
                            continue;
                        int len = pl.count;
                        var keys = new List<string>();
                        for (int j = 0; j < len; j++)
                        {
                            dynamic media = pl.Item(j);
                            try
                            {
                                string url = media.sourceURL;
                                if (!string.IsNullOrEmpty(url) && string.Equals((string)media.getItemInfo("MediaType"), "audio", StringComparison.OrdinalIgnoreCase))
                                    keys.Add(SourceRow.Hash(url.Trim().ToUpperInvariant()));
                            }
                            finally { Release(media); }
                        }
                        if (keys.Count > 0)
                            data.Playlists[(string)pl.name] = keys.ToArray();
                    }
                    catch { data.Errors++; }
                    finally { Release(pl); }
                }
                Release(lists);
                Release(col);
            }
            catch { data.Errors++; }
        }
        finally { Release(items); Release(player); }
    }
}
