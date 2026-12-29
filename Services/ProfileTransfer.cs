using Microsoft.Data.Sqlite;

namespace Opal;

internal sealed partial class Library
{
    // Keep the snapshot's original references intact. Only resolve known profile assets.
    internal string LocalAsset(string path)
    {
        if (!portable || string.IsNullOrEmpty(path)) return path;
        var parts = path.Replace('\\', '/').Split('/');
        if (parts.Length < 2 || parts[^2] is not ("Art" or "Covers" or "MusicBrainz")
            || parts[^1] is "" or "." or ".." || parts[^1].Contains(':')) return path;
        var local = Path.Combine(Root, parts[^2], parts[^1]);
        return File.Exists(local) ? local : path;
    }

    internal sealed record Proposal(string Id, string Original, string? Candidate, string? Problem);

    // A review owns a private snapshot. Publication is one sibling directory rename,
    // never an overwrite. Disposing an abandoned review discards only its staging tree.
    internal sealed class Transfer : IDisposable
    {
        readonly string destination, stage;
        readonly FileStream guard;
        readonly Dictionary<string, Proposal> proposals = new();
        readonly Dictionary<string, (long Size, DateTime Time)> observed = new();
        static (long, DateTime) Stamp(string path)
        {
            var file = new FileInfo(path);
            return (file.Length, file.LastWriteTimeUtc);
        }
        public IReadOnlyCollection<Proposal> Tracks => proposals.Values;
        public long Events { get; }
        public long Intervals { get; }
        bool published, disposed;

        SqliteConnection Connect(string root, SqliteOpenMode mode)
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(root, "library.db"), Mode = mode, Pooling = false
            }.ToString());
            connection.Open();
            return connection;
        }

        public Transfer(string source, string target, IReadOnlyDictionary<string, string> roots,
            CancellationToken token = default)
        {
            source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
            destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
            var parent = Path.GetDirectoryName(destination) ?? throw new IOException("Choose a new profile.");
            if (Path.Exists(destination) || destination.StartsWith(source + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new IOException("Choose a new profile outside the source.");
            Directory.CreateDirectory(parent);
            stage = destination + ".pending-" + Guid.NewGuid().ToString("N");
            guard = new FileStream(destination + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                token.ThrowIfCancellationRequested();
                using var from = Connect(source, SqliteOpenMode.ReadOnly);
                if (Number(from, "PRAGMA user_version") != 1) throw new InvalidDataException("Expected Windows v1.");
                Directory.CreateDirectory(stage);
                using var db = Connect(stage, SqliteOpenMode.ReadWriteCreate);
                from.BackupDatabase(db);
                Check(db);
                Events = Number(db, "SELECT count(*) FROM events");
                Intervals = Number(db, "SELECT count(*) FROM history");
                Query(db, "SELECT id,source FROM songs", r =>
                {
                    token.ThrowIfCancellationRequested();
                    var id = r.GetString(0);
                    string path = r.GetString(1);
                    var matches = roots.Select(pair => Map(path, pair.Key, pair.Value)).OfType<string>().ToArray();
                    var candidate = matches.Length == 1 ? matches[0] : null;
                    string? problem = matches.Length switch
                    {
                        0 => "Unmapped", > 1 => "Ambiguous roots",
                        _ => File.Exists(candidate) ? null : "Offline"
                    };
                    if (problem == null) observed[id] = Stamp(candidate!);
                    proposals.Add(id, new(id, path, candidate, problem));
                });
                foreach (var group in Tracks.Where(p => p.Candidate != null)
                    .GroupBy(p => p.Candidate!, TrackPath.Comparer).Where(g => g.Count() > 1))
                    foreach (var p in group) proposals[p.Id] = p with { Problem = "Collision" };
                foreach (var name in new[] { "Art", "Covers", "MusicBrainz", "Backups" })
                {
                    var folder = Path.Combine(source, name);
                    if (Directory.Exists(folder)) Copy(folder, Path.Combine(stage, name), token);
                }
            }
            catch { Dispose(); throw; }
        }

        internal static string? Map(string path, string windowsRoot, string mount)
        {
            var prefix = windowsRoot.Replace('/', '\\').TrimEnd('\\') + "\\";
            var value = path.Replace('/', '\\');
            if (!Path.IsPathFullyQualified(mount) || !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;
            var parts = value[prefix.Length..].Split('\\');
            if (parts.Any(p => p is "" or "." or ".." || p.Contains(':'))) return null;
            return Path.GetFullPath(Path.Combine(mount, Path.Combine(parts)));
        }

        static void Copy(string src, string dest, CancellationToken token)
        {
            if (File.GetAttributes(src).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Profile contains a link. Review it before copying.");
            Directory.CreateDirectory(dest);
            foreach (string file in Directory.EnumerateFileSystemEntries(src))
            {
                token.ThrowIfCancellationRequested();
                var to = Path.Combine(dest, Path.GetFileName(file));
                var attrs = File.GetAttributes(file);
                if (attrs.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Unexpected profile link.");
                if (attrs.HasFlag(FileAttributes.Directory)) Copy(file, to, token);
                else File.Copy(file, to);
            }
        }

        static void Check(SqliteConnection db)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check";
            if (!Equals(cmd.ExecuteScalar(), "ok")) throw new InvalidDataException("Snapshot failed integrity check.");
        }

        public void Publish(IReadOnlySet<string> approved, CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (published || approved.Any(id => !proposals.TryGetValue(id, out var p) || p.Problem != null))
                throw new InvalidOperationException("Review missing or conflicting tracks.");
            using (var db = Connect(stage, SqliteOpenMode.ReadWrite))
            {
                using var tx = db.BeginTransaction();
                Execute(db, tx, LocationsSchema);
                foreach (var p in Tracks)
                {
                    token.ThrowIfCancellationRequested();
                    string? chosen = approved.Contains(p.Id) ? p.Candidate : null;
                    if (chosen != null && Stamp(chosen) != observed[p.Id]) throw new IOException("Reviewed file changed.");
                    Execute(db, tx, "INSERT INTO locations VALUES($0,'windows',$1,$2)",
                        p.Id, p.Original, (object?)chosen ?? DBNull.Value);
                }
                Execute(db, tx, "DELETE FROM settings WHERE key IN ('share','archive','live')");
                token.ThrowIfCancellationRequested();
                tx.Commit();
                Check(db);
            }
            token.ThrowIfCancellationRequested();
            Directory.Move(stage, destination);
            published = true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { if (!published && Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
            finally { guard.Dispose(); }
        }
    }
}
