using Microsoft.Data.Sqlite;
namespace Opal;

internal sealed partial class Library
{
    public readonly string Root;
    readonly bool portable;
    readonly Action<ImportData, Action<string>>? liveReader;
    static readonly JsonSerializerOptions Options = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };
    public Library(string root, Action<ImportData, Action<string>>? liveReader = null, bool? portable = null)
    {
        this.liveReader = liveReader;
        this.portable = portable ?? !OperatingSystem.IsWindows();
        Directory.CreateDirectory(root);
        Root = root;
        using var db = Open();
        long version = Number(db, "PRAGMA user_version");
        if (version == (this.portable ? 2 : 1)) return;
        if (version != 0 || Number(db, "SELECT count(*) FROM sqlite_master") != 0)
            throw new InvalidDataException($"Unsupported profile version {version}. Use a separate profile copy.");
        Exec(db, "PRAGMA journal_mode=WAL;");
        using var tx = db.BeginTransaction();
        Execute(db, tx, """
            CREATE TABLE IF NOT EXISTS songs(id TEXT PRIMARY KEY,data TEXT,source TEXT,tags TEXT);
            CREATE TABLE IF NOT EXISTS history(id TEXT,utc INTEGER,plays INTEGER,PRIMARY KEY(id,utc));
            CREATE TABLE IF NOT EXISTS moves(old TEXT PRIMARY KEY,new TEXT,accepted INTEGER);
            CREATE TABLE IF NOT EXISTS events(event TEXT PRIMARY KEY,id TEXT,utc INTEGER);
            CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY,value TEXT);
            CREATE INDEX IF NOT EXISTS pertrack ON events(id);
            PRAGMA user_version=1;
            """);
        if (this.portable) Execute(db, tx, LocationsSchema);
        tx.Commit();
    }
    const string LocationsSchema = """
        CREATE TABLE locations(id TEXT PRIMARY KEY, platform TEXT NOT NULL, original TEXT NOT NULL, path TEXT UNIQUE);
        PRAGMA user_version=2;
        """;
    static long Number(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return (long)cmd.ExecuteScalar()!;
    }
    static int Execute(SqliteConnection db, SqliteTransaction tx, string sql, params object[] values)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("$" + i, values[i]);
        return cmd.ExecuteNonQuery();
    }
    SqliteConnection Open()
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(Root, "library.db") }.ToString());
        c.Open();
        return c;
    }
    static int Exec(SqliteConnection db, string sql, params object[] values)
    {
        using var c = db.CreateCommand();
        c.CommandText = sql;
        for (var i = 0; i < values.Length; i++)
            c.Parameters.AddWithValue("$" + i, values[i]);
        return c.ExecuteNonQuery();
    }
    static void Query(SqliteConnection db, string sql, Action<SqliteDataReader> action)
    {
        using var c = db.CreateCommand();
        c.CommandText = sql;
        using var reader = c.ExecuteReader();
        while (reader.Read())
            action(reader);
    }
    public T Get<T>(string key, T fallback)
    {
        using var db = Open();
        using var q = db.CreateCommand();
        q.CommandText = "SELECT value FROM settings WHERE key=$key";
        q.Parameters.AddWithValue("$key", key);
        return q.ExecuteScalar() is string data ? JsonSerializer.Deserialize<T>(data, Options) ?? fallback : fallback;
    }
    public void Put<T>(string key, T val)
    {
        using var db = Open();
        Exec(db, "INSERT OR REPLACE INTO settings VALUES($0,$1)", key, JsonSerializer.Serialize(val, Options));
    }
    public bool Complete(string id, string token, long ticks, double? duration = null)
    {
        using var db = Open();
        if (!portable || duration is not double measured || measured <= 0 || !double.IsFinite(measured))
            return Exec(db, "INSERT OR IGNORE INTO events VALUES($0,$1,$2)", token, id, ticks) > 0;

        // The scanner can misestimate MP3 length. Replace only the stored estimate,
        // never the music file or the projected row (which includes aggregated plays).
        using var tx = db.BeginTransaction();
        if (Execute(db, tx, "INSERT OR IGNORE INTO events VALUES($0,$1,$2)", token, id, ticks) == 0)
            return false;
        Execute(db, tx, "UPDATE songs SET data=json_set(data,'$.Seconds',$1) WHERE id=$0", id, measured);
        tx.Commit();
        return true;
    }
    public List<(string Old, string New, bool Accepted)> Links()
    {
        var result = new List<(string, string, bool)>();
        using var db = Open();
        Query(db, "SELECT old,new,accepted FROM moves", r => result.Add((r.GetString(0), r.GetString(1), r.GetBoolean(2))));
        return result;
    }
    public void Link(string from, bool accept)
    {
        using var db = Open();
        Exec(db, "UPDATE moves SET accepted=$0 WHERE old=$1", accept ? 1 : 0, from);
    }
    const string EditsKey = "metadata";
    internal void CommitMetadata(TagChange[] batch)
    {
        var edits = Get(EditsKey, new Dictionary<string, Dictionary<string, string>>());
        foreach (var edit in batch)
        {
            string id = edit.Track.Song.Id;
            if (!edits.TryGetValue(id, out var fields))
                edits[id] = fields = new();
            foreach (var (name, value) in edit.Changes)
                fields[name] = value;
            if (edit.Changes.ContainsKey("Title"))
                fields.TryAdd("Display title", edit.Track.Song.Title);
        }
        Put(EditsKey, edits);
    }
    internal static string Canonical(string id, Dictionary<string, string> aliases)
    {
        for (int i = 0; i < aliases.Count && aliases.TryGetValue(id, out var next); i++)
            id = next;
        return id;
    }
    public List<Song> Load()
    {
        using var db = Open();
        var items = new Dictionary<string, Song>();
        Query(db, "SELECT data FROM songs", r => { var x = JsonSerializer.Deserialize<Song>(r.GetString(0), Options)!; items[x.Id] = x; });
        var aliases = Links().Where(l => l.Accepted).ToDictionary(l => l.Old, l => l.New);
        string Canon(string id) => Canonical(id, aliases);
        foreach (var k in aliases.Keys)
            if (items.ContainsKey(Canon(k)))
                items.Remove(k);
        Query(db, "SELECT id,count(*),max(utc) FROM events GROUP BY id", r =>
        {
            if (items.TryGetValue(Canon(r.GetString(0)), out var s))
            {
                s.Local += r.GetInt64(1);
                s.Recent = Math.Max(s.Recent, r.GetInt64(2));
            }
        });
        foreach (var (id, f) in Get(EditsKey, new Dictionary<string, Dictionary<string, string>>()))
        {
            if (!items.TryGetValue(Canon(id), out var song))
                continue;
            song.Title = f.GetValueOrDefault("Display title", song.Title);
            if (song.Title == "")
                song.Title = f.GetValueOrDefault("Title", song.Original);
            song.Original = f.GetValueOrDefault("Title", song.Original);
            song.Artist = f.GetValueOrDefault("Artist", song.Artist);
            if (f.ContainsKey("Artist"))
                song.Credits = song.Artist;
            song.Album = f.GetValueOrDefault("Album", song.Album);
            song.AlbumArtist = f.GetValueOrDefault("Album artist", song.AlbumArtist);
            song.Release = f.GetValueOrDefault("Release ID", song.Release);
            song.Genre = f.GetValueOrDefault("Genre", song.Genre);
            song.Cover = f.GetValueOrDefault("Artwork", song.Cover);
            if (f.TryGetValue("Date", out var date))
                song.Year = date.Length >= 4 ? date[..4] : "";
        }
        if (portable)
            Query(db, "SELECT id,path FROM locations", r =>
            {
                if (!items.TryGetValue(r.GetString(0), out var track)) return;
                string location = r.IsDBNull(1) ? "" : r.GetString(1);
                track.Cover = LocalAsset(track.Cover);
                // Availability.Missing probes the filesystem off the UI thread.
                // Preserve the scanner's last known state for native paths. Only
                // a reviewed mapping can supersede a foreign availability flag.
                track.Missing = location == "" || (location == track.Path && track.Missing);
                track.Path = location;
            });
        Song.GroupExtensions(items.Values);
        return items.Values.ToList();
    }
    public string Import(string archive, bool live, string folder, Action<string> progress, IReadOnlyDictionary<string, string>? displayTitles = null)
    {
        var data = new ImportData();
        progress("Checking listening history…");
        if (archive.Length > 0)
            data.ReadArchive(archive);
        if (live)
        {
            if (liveReader == null) throw new PlatformNotSupportedException("Live WMPL import requires Windows.");
            liveReader(data, progress);
        }
        if (folder.Length > 0)
        {
            var locations = new Dictionary<string, string>(TrackPath.Comparer);
            if (portable)
            {
                using var lookup = Open();
                Query(lookup, "SELECT path,id FROM locations WHERE path IS NOT NULL",
                    r => locations.Add(r.GetString(0), r.GetString(1)));
            }
            data.ReadFolder(Path.GetFullPath(folder), locations);
        }
        var tracks = data.Scan(Root, progress).ToArray();
        if (tracks.Length == 0)
            throw new InvalidDataException("No songs found.");
        if (displayTitles != null && (data.Errors > 0 || tracks.Length != displayTitles.Count ||
            tracks.Any(s => s.Missing || !displayTitles.ContainsKey(s.Path))))
            throw new InvalidDataException("Could not read all the saved tracks.");
        Song.GroupExtensions(tracks);
        var prior = Load();
        var rejected = Links().Where(x => !x.Accepted).Select(l => l.Old).ToHashSet();
        var existing = prior.ToDictionary(s => s.Id);
        var candidates = prior.Where(s => !rejected.Contains(s.Id) && !data.Latest.ContainsKey(s.Id) && !File.Exists(s.Path)).ToLookup(s => s.Original + "|" + s.Album + "|" + s.AlbumArtist + "|" + s.Number + "|" + s.Disc);
        foreach (var s in tracks)
        {
            if (existing.TryGetValue(s.Id, out var prev))
            {
                if (s.Imported < prev.Imported)
                {
                    s.Imported = prev.Imported;
                    if (folder.Length == 0)
                        data.Resets++;
                }
                if (s.Missing)
                {
                    s.Original = prev.Original;
                    s.Number = prev.Number;
                    s.Disc = prev.Disc;
                    s.Cover = prev.Cover;
                    s.Release = prev.Release;
                    s.Year = prev.Year;
                    s.Genre = prev.Genre;
                    s.Credits = prev.Credits;
                    s.AlbumArtist = prev.AlbumArtist;
                    s.Added = prev.Added;
                    if (s.Seconds == 0)
                        s.Seconds = prev.Seconds;
                }
                if (folder.Length > 0 && s.Title == s.Original)
                    s.Title = prev.Title;
                s.Recent = Math.Max(s.Recent, prev.Recent);
                continue;
            }
            if (displayTitles?.TryGetValue(s.Path, out var display) == true && !string.IsNullOrWhiteSpace(display))
                s.Title = display;
            var k = s.Original + "|" + s.Album + "|" + s.AlbumArtist + "|" + s.Number + "|" + s.Disc;
            var matched = candidates[k].Where(p => Math.Abs(p.Seconds - s.Seconds) < .05 && p.Artist == s.Artist && s.Seconds > 0).ToArray();
            if (!portable && matched.Length == 1 && tracks.Count(x => x.Original == s.Original && x.Album == s.Album && x.AlbumArtist == s.AlbumArtist && x.Number == s.Number && x.Disc == s.Disc) == 1)
            {
                var old = matched[0];
                data.Moves.Add((old.Id, s.Id));
                s.Imported = Math.Max(s.Imported, old.Imported);
                s.Recent = Math.Max(s.Recent, old.Recent);
            }
        }
        progress("Saving library…");
        using var db = Open();
        using var tx = db.BeginTransaction();
        void Run(string sql, params object[] args) => Execute(db, tx, sql, args);
        using var history = db.CreateCommand();
        history.Transaction = tx;
        history.CommandText = "INSERT OR IGNORE INTO history VALUES($id,$utc,$count)";
        var id = history.Parameters.Add("$id", SqliteType.Text);
        var time = history.Parameters.Add("$utc", SqliteType.Integer);
        var count = history.Parameters.Add("$count", SqliteType.Integer);
        history.Prepare();
        var sources = Get("paths", new Dictionary<string, string>());
        var lastRows = new Dictionary<string, SourceRow>();
        var previous = new Dictionary<string, long>();
        var recent = new Dictionary<string, long>();
        var moves = data.Moves.GroupBy(m => m.New).ToDictionary(g => g.Key, g => g.First().Old);
        foreach (var snap in data.History)
        {
            time.Value = snap.CapturedAtUtc.UtcTicks;
            foreach (var row in snap.Tracks)
            {
                if (string.IsNullOrWhiteSpace(row.SourceUrl))
                    continue;
                var key = row.Key;
                sources[key] = row.SourceUrl;
                lastRows[key] = row;
                id.Value = key;
                count.Value = row.PlayCount;
                history.ExecuteNonQuery();
                var before = moves.GetValueOrDefault(key, key);
                if (previous.TryGetValue(previous.ContainsKey(key) ? key : before, out long pc) && row.PlayCount > pc)
                    recent[key] = snap.CapturedAtUtc.UtcTicks;
                previous[key] = row.PlayCount;
            }
        }
        foreach (var s in tracks)
        {
            if (portable)
                Run("INSERT INTO locations VALUES($0,$1,$2,$2) ON CONFLICT(id) DO NOTHING",
                    s.Id, s.Path.StartsWith('/') ? "linux" : "windows", s.Path);
            sources[s.Id] = s.Path;
            if (s.Recent == 0 || data.Latest[s.Id].Tags.Count == 0)
                s.Recent = Math.Max(s.Recent, recent.GetValueOrDefault(s.Id));
            Run("INSERT INTO songs VALUES($0,$1,$2,$3) ON CONFLICT(id) DO UPDATE SET data=$1,source=$2,tags=CASE WHEN $3='{}' THEN songs.tags ELSE $3 END", s.Id, JsonSerializer.Serialize(s, Options), s.Path, JsonSerializer.Serialize(data.Latest[s.Id].Tags));
        }
        foreach (var m in data.Moves)
        {
            if (lastRows.TryGetValue(m.Old, out var r))
            {
                var lost = new Song { Title = r.Title, Original = r.Title, Artist = r.Artist, Album = r.Album, AlbumArtist = r.Artist, Path = r.SourceUrl, Id = r.Key, Imported = r.PlayCount, Missing = true };
                Run("INSERT OR IGNORE INTO songs VALUES($0,$1,$2,'{}')", m.Old, JsonSerializer.Serialize(lost, Options), r.SourceUrl);
            }
        }
        foreach (var move in data.Moves)
            Run("INSERT OR IGNORE INTO moves VALUES($0,$1,1)", move.Old, move.New);
        foreach (var s in prior)
            if (!portable || s.Path != "") sources[s.Id] = s.Path;
        Run("INSERT OR REPLACE INTO settings VALUES('paths',$0)", JsonSerializer.Serialize(sources));
        if (live)
            Run("INSERT OR REPLACE INTO settings VALUES('wmpLists',$0)", JsonSerializer.Serialize(data.Playlists));
        tx.Commit();
        return $"{tracks.Length:N0} tracks · {data.History.Count} snapshots · {data.Moves.Count} matches · {data.Ambiguous} uncertain · {data.Resets} lower counts · {data.Errors} read errors";
    }
}
