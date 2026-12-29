using System.Threading;
namespace Opal;

internal sealed record Relocation(Song From, Song To);

internal sealed partial class Library
{
    // Reuse the importer's tag normalization without writing artwork or importing neighbours.
    static Song? ReadCandidate(string path)
    {
        var data = new ImportData();
        var row = new SourceRow(path, "", "", "", "", 0);
        data.Latest.Add(row.Key, row);
        var track = data.Scan(null, _ => { }).Single();
        return data.Errors == 0 && !track.Missing && track.Seconds > 0 ? track : null;
    }

    static (string, string, string, string, uint, uint) Identity(Song s) =>
        (s.Original, s.Artist, s.Album, s.AlbumArtist, s.Disc, s.Number);

    static bool Matches(Song before, Song after) => Identity(before) == Identity(after)
        && Math.Abs(before.Seconds - after.Seconds) < .05
        && (before.Release == "" || after.Release == "" || before.Release == after.Release);

    public Relocation[] FindMoves(Song[] missing, string folder, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var known = new HashSet<string>();
        using (var db = Open())
            Query(db, "SELECT id FROM songs UNION SELECT old FROM moves UNION SELECT new FROM moves",
                r => known.Add(r.GetString(0)));
        var decided = Links().Select(x => x.Old).ToHashSet();
        var wanted = missing.DistinctBy(s => s.Id)
            .Where(s =>
            {
                token.ThrowIfCancellationRequested();
                return s.Path != "" && s.Seconds > 0 && !decided.Contains(s.Id) && !File.Exists(s.Path);
            })
            .ToLookup(Identity);
        var results = new List<Relocation>();
        if (wanted.Count == 0) return [];
        foreach (var path in ImportData.AudioFiles(folder, token))
        {
            var id = TrackPath.Key(path);
            if (known.Contains(id) || ReadCandidate(path) is not Song candidate) continue;
            foreach (var source in wanted[Identity(candidate)])
                if (Matches(source, candidate))
                    results.Add(new(source, candidate));
        }
        return results.ToArray();
    }

    public void ConfirmMoves(Relocation[] chosen)
    {
        if (chosen.Length == 0 || chosen.DistinctBy(x => x.From.Id).Count() != chosen.Length ||
            chosen.DistinctBy(x => x.To.Id).Count() != chosen.Length)
            throw new InvalidOperationException("Choose one file per track.");
        // Do all media I/O before taking a write lock. Recheck the files after review.
        foreach (var (from, to) in chosen)
            if (File.Exists(from.Path) || ReadCandidate(to.Path) is not Song target ||
                target.Id != to.Id || !Matches(from, target))
                throw new IOException("The files changed during review. Check the tracks again.");

        using var db = Open();
        using var tx = db.BeginTransaction();
        var paths = Get("paths", new Dictionary<string, string>());
        foreach (var (from, to) in chosen)
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.Parameters.AddWithValue("$old", from.Id);
            cmd.Parameters.AddWithValue("$new", to.Id);
            cmd.Parameters.AddWithValue("$path", to.Path);
            cmd.CommandText = """
                SELECT data FROM songs WHERE id=$old
                AND NOT EXISTS (SELECT 1 FROM songs WHERE id=$new)
                AND NOT EXISTS (SELECT 1 FROM moves WHERE old IN ($old,$new) OR new=$new)
                """;
            if (cmd.ExecuteScalar() is not string json)
                throw new InvalidOperationException("The library changed during review. Check the tracks again.");
            // Clone the stored row, never the view model with already aggregated listens.
            var copy = JsonSerializer.Deserialize<Song>(json, Options)!;
            copy.Id = to.Id;
            copy.Path = to.Path;
            copy.Missing = false;
            cmd.Parameters.AddWithValue("$data", JsonSerializer.Serialize(copy, Options));
            cmd.CommandText = """
                INSERT INTO songs SELECT $new,$data,$path,tags FROM songs WHERE id=$old;
                INSERT INTO moves VALUES($old,$new,1);
                """;
            cmd.ExecuteNonQuery();
            if (portable)
                Execute(db, tx, "INSERT INTO locations VALUES($0,$1,$2,$2)", to.Id,
                    to.Path.StartsWith('/') ? "linux" : "windows", to.Path);
            paths[from.Id] = from.Path;
            paths[to.Id] = to.Path;
        }
        using var save = db.CreateCommand();
        save.Transaction = tx;
        save.CommandText = "INSERT OR REPLACE INTO settings VALUES('paths',$paths)";
        save.Parameters.AddWithValue("$paths", JsonSerializer.Serialize(paths));
        save.ExecuteNonQuery();
        tx.Commit();
    }
}
