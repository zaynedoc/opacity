using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
namespace Opal;

internal sealed record SourceRow(string SourceUrl, string Title, string Artist, string Album, string Duration, long PlayCount, string AlbumArtUrl = "")
{
    public string Key => Hash(SourceUrl.Trim().ToUpperInvariant());
    public string Signature => string.Join("\u001f", Path.GetFileName(SourceUrl), Title.Trim(), Artist.Trim(), Album.Trim(), Duration).ToUpperInvariant();
    public Dictionary<string, string> Tags { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
internal sealed record Snapshot(DateTimeOffset CapturedAtUtc, SourceRow[] Tracks);
internal sealed class ImportData
{
    public List<Snapshot> History = new();
    public Dictionary<string, SourceRow> Latest = new();
    public Dictionary<string, string[]> Playlists = new();
    public List<(string Old, string New)> Moves = new();
    public Dictionary<string, string> Arts = new();
    public int Errors, Resets, Ambiguous;
    public DateTimeOffset Captured;
    public void ReadArchive(string root)
    {
        var folder = Path.Combine(root, "snapshots");
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException("Choose Wrap’s data folder containing snapshots.");
        foreach (var file in Directory.GetFiles(folder, "*.json"))
        {
            var s = JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(file)) ?? throw new InvalidDataException(Path.GetFileName(file));
            if (s.Tracks == null || s.CapturedAtUtc == default)
                throw new InvalidDataException(Path.GetFileName(file));
            History.Add(s);
        }
        if (History.Count == 0)
            throw new InvalidDataException("No snapshots found.");
        History.Sort((a, b) => a.CapturedAtUtc.CompareTo(b.CapturedAtUtc));
        foreach (var s in History)
        {
            Observe(s);
        }
    }
    public void Observe(Snapshot s)
    {
        var next = s.Tracks.Where(x => !string.IsNullOrWhiteSpace(x.SourceUrl)).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.MaxBy(x => x.PlayCount)!);
        var before = Latest.ToLookup(x => x.Value.Signature);
        var after = next.ToLookup(x => x.Value.Signature);
        foreach (var (key, row) in next)
        {
            if (Latest.TryGetValue(key, out var prior))
            {
                if (prior.PlayCount > row.PlayCount)
                    Resets++;
                continue;
            }
            var candidates = before[row.Signature].ToArray();
            if (candidates.Length == 0)
                continue;
            if (candidates.Length != 1 || after[row.Signature].Count() != 1 || next.ContainsKey(candidates[0].Key) || row.PlayCount < candidates[0].Value.PlayCount)
            {
                Ambiguous++;
                continue;
            }
            Moves.Add((candidates[0].Key, key));
        }
        Latest = next;
        Captured = s.CapturedAtUtc;
    }
    public void ReadLive(Action<string> progress)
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
                        catch { Errors++; return ""; }
                    }
                    if (!Get("MediaType").Equals("audio", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string path = Get("SourceURL");
                    if (path.Length == 0)
                    {
                        Errors++;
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
            Observe(new Snapshot(DateTimeOffset.UtcNow, rows.ToArray()));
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
                            Playlists[(string)pl.name] = keys.ToArray();
                    }
                    catch { Errors++; }
                    finally { Release(pl); }
                }
                Release(lists);
                Release(col);
            }
            catch { Errors++; }
        }
        finally { Release(items); Release(player); }
    }
    internal static IEnumerable<string> AudioFiles(string folder, System.Threading.CancellationToken token)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var path in Directory.EnumerateFiles(folder, "*", options))
        {
            token.ThrowIfCancellationRequested();
            if (Path.GetExtension(path).ToLowerInvariant() is ".mp3" or ".flac" or ".m4a" or ".wav" or ".aac" or ".wma" or ".ogg" or ".alac")
                yield return path;
        }
    }
    public void ReadFolder(string folder)
    {
        foreach (var path in AudioFiles(folder, default))
        {
            var row = new SourceRow(path, "", "", "", "", 0);
            Latest.TryAdd(row.Key, row);
        }
        if (Latest.Count == 0)
            throw new InvalidDataException("No supported audio files found.");
        Captured = DateTimeOffset.UtcNow;
    }
    public IEnumerable<Song> Scan(string? root, Action<string> progress)
    {
        var art = root == null ? null : Directory.CreateDirectory(Path.Combine(root, "Art")).FullName;
        var folders = new Dictionary<string, string>();
        int i = 0;
        foreach (var (key, r) in Latest)
        {
            if (i++ % 40 == 0)
                progress($"Reading tags   {i:N0} / {Latest.Count:N0}");
            string Attr(string name) => r.Tags.GetValueOrDefault(name, "");
            static string First(params string?[] values) => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
            var path = r.SourceUrl;
            var dir = Path.GetDirectoryName(path) ?? "";
            var song = new Song { Id = key, Path = path, Title = r.Title, Artist = r.Artist, Album = r.Album, AlbumArtist = Attr("WM/AlbumArtist"), Genre = Attr("WM/Genre"), Year = Attr("WM/Year"), Imported = r.PlayCount, Added = Captured.UtcTicks };
            if (DateTimeOffset.TryParse(Attr("UserLastPlayedTime"), out var last))
                song.Recent = last.UtcTicks;
            double.TryParse(r.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out song.Seconds);
            uint.TryParse(Attr("WM/TrackNumber"), out song.Number);
            uint.TryParse(Attr("WM/PartOfSet"), out song.Disc);
            song.Missing = !File.Exists(path);
            if (!song.Missing)
                try
                {
                    using var file = TagLib.File.Create(path);
                    var tag = file.Tag;
                    song.Original = tag.Title ?? "";
                    song.AlbumArtist = First(tag.JoinedAlbumArtists, song.AlbumArtist);
                    song.Artist = First(song.Artist, tag.JoinedPerformers);
                    song.Album = First(song.Album, tag.Album);
                    song.Genre = First(tag.FirstGenre, song.Genre);
                    song.Year = tag.Year > 0 ? tag.Year.ToString() : song.Year;
                    if (tag.Track > 0)
                        song.Number = tag.Track;
                    if (tag.Disc > 0)
                        song.Disc = tag.Disc;
                    if (song.Seconds <= 0)
                        song.Seconds = file.Properties.Duration.TotalSeconds;
                    song.Release = tag.MusicBrainzReleaseId ?? "";
                    song.Credits = string.Join(" ", tag.Performers);
                    song.Added = File.GetCreationTimeUtc(path).Ticks;
                    string? cover = null;
                    if (art != null && !folders.TryGetValue(dir, out cover))
                    {
                        cover = new[] { "Folder.jpg", "cover.jpg", "cover.png", "front.jpg" }.Select(x => Path.Combine(dir, x)).FirstOrDefault(File.Exists) ?? "";
                        if (cover.Length == 0 && tag.Pictures.FirstOrDefault() is { } pic)
                        {
                            var data = pic.Data.Data;
                            cover = Path.Combine(art, Convert.ToHexString(SHA256.HashData(data)) + ".img");
                            if (!File.Exists(cover))
                                File.WriteAllBytes(cover, data);
                        }
                        if (cover.Length == 0 && Directory.Exists(dir))
                            cover = Directory.EnumerateFiles(dir, "AlbumArt*Large.jpg").FirstOrDefault() ?? "";
                        if (cover.Length > 0)
                            folders[dir] = cover;
                    }
                    song.Cover = cover ?? "";
                    if (art != null && string.IsNullOrEmpty(song.Cover) && File.Exists(r.AlbumArtUrl))
                        song.Cover = r.AlbumArtUrl;
                }
                catch { Errors++; }
            song.Original = First(song.Original, song.Title, Path.GetFileNameWithoutExtension(path));
            song.Title = First(song.Title, song.Original);
            if (song.Title.EndsWith(" (" + song.Original + ")", StringComparison.Ordinal))
                song.Title = song.Title[..^(song.Original.Length + 3)];
            song.Artist = First(song.Artist, song.AlbumArtist, "Unknown artist");
            song.AlbumArtist = First(song.AlbumArtist, song.Artist);
            song.Album = First(song.Album, "Unknown album");
            song.Genre = First(song.Genre, "Unknown genre");
            yield return song;
        }
    }
}
internal sealed class Song
{
    public string Id = "", Path = "", Title = "", Original = "", Artist = "", Album = "", Genre = "", AlbumArtist = "", Year = "", Cover = "", Credits = "", Release = "";
    public long Imported, Local, Recent, Added;
    public uint Disc, Number;
    public bool Missing;
    public double Seconds;
    public long Plays => Imported + Local;
    [System.Text.Json.Serialization.JsonIgnore] public string GroupRelease = "";
    public string AlbumKey => GroupRelease != "" ? GroupRelease : Release.Length > 0 ? Release : Album + "\u001f" + AlbumArtist;
    // A retailer extension can share an album without sharing its MusicBrainz identifiers.
    public static void GroupExtensions(IEnumerable<Song> tracks)
    {
        foreach (var group in tracks.GroupBy(s => (s.AlbumArtist, s.Album)))
        {
            var releases = group.Select(x => x.Release).Where(x => x.Length > 0).Distinct().Take(2).ToArray();
            if (releases.Length != 1)
                continue;
            foreach (var track in group.Where(x => x.Release == ""))
                track.GroupRelease = releases[0];
        }
    }
    public string Search => string.Join(" ", Title, Original, Artist, Album, Credits, AlbumArtist, Genre);
}
