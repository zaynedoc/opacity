using Microsoft.Data.Sqlite;
using Opal;

internal static class TransferChecks
{
    static void Reject<T>(Action run) where T : Exception
    {
        try { run(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    public static void Run(string root, Action<bool, string> check)
    {
        root = Path.GetFullPath(root);
        var profile = ProfilePaths.Resolve(false, root, "", key => key switch
        {
            "XDG_STATE_HOME" => root, "XDG_CACHE_HOME" => "relative", _ => null
        });
        check(profile.State == Path.Combine(root, "opacity") && profile.Cache == Path.Combine(root, ".cache", "opacity")
            && profile.Data == Path.Combine(root, ".local", "share", "opacity"), "XDG defaults and absolute overrides");
        var isolated = ProfilePaths.Resolve(false, "", "", key => key == "OPACITY_PROFILE" ? root : null);
        check(isolated.Data == root && isolated.Cache.StartsWith(root) && isolated.State.StartsWith(root), "isolated profile overrides XDG");
        check(TrackPath.Key("/A") != TrackPath.Key("/a") && TrackPath.Key("/A ") != TrackPath.Key("/A")
            && TrackPath.Key(@"C:\Music\A") == TrackPath.Key(@"c:\music\a"), "exact Linux identity and legacy Windows identity");
        var src = Path.Combine(root, "snapshot");
        var mount = Directory.CreateDirectory(Path.Combine(root, "mount")).FullName;
        var audio = Path.Combine(mount, "Song.wav");
        File.WriteAllBytes(audio, [1, 2]);
        var map = new Dictionary<string, string> { [@"C:\Music"] = mount };
        check(Library.Transfer.Map(@"C:\Music\..\other", @"C:\Music", mount) == null &&
            Library.Transfer.Map(@"C:\Music2\file", @"C:\Music", mount) == null, "mapping requires a complete safe path prefix");
        var row = new SourceRow(@"C:\Music\Song.wav", "Song", "Artist", "Album", "4", 9);
        var other = row with { SourceUrl = @"D:\Other\Song.wav", Title = "Offline", PlayCount = 2 };
        var source = new Library(src, (data, _) =>
        {
            var snapshot = new Snapshot(DateTimeOffset.UnixEpoch, [row, other]);
            data.History.Add(snapshot);
            data.Observe(snapshot);
            data.Playlists["Ordered"] = [row.Key, other.Key, row.Key];
        }, portable: false);
        source.Import("", true, "", _ => { });
        source.Complete(row.Key, "listen", 123456);
        source.Put("share", true);
        source.Put("home", "layout");
        var art = Directory.CreateDirectory(Path.Combine(src, "Art")).FullName;
        File.WriteAllText(Path.Combine(art, "cover.jpg"), "fixture");
        source.Put("metadata", new Dictionary<string, Dictionary<string, string>>
        {
            [row.Key] = new() { ["Display title"] = "Local", ["Release ID"] = "edition", ["Artwork"] = @"C:\Old\Art\cover.jpg" }
        });
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Path.Combine(src, "library.db"), Pooling = false }.ToString());
        db.Open();
        using var c = db.CreateCommand();
        c.CommandText = "INSERT INTO moves VALUES('alias',$id,1),('rejected',$id,0)";
        c.Parameters.AddWithValue("$id", row.Key);
        c.ExecuteNonQuery();
        var target = Path.Combine(root, "aborted");
        using (var review = new Library.Transfer(src, target, map))
        {
            Reject<IOException>(() => new Library.Transfer(src, target, map).Dispose());
            Reject<OperationCanceledException>(() => review.Publish(new HashSet<string>(), new CancellationToken(true)));
        }
        check(!Directory.Exists(target) && !Directory.EnumerateDirectories(root, "aborted.pending-*").Any(),
            "exclusive review and rollback after migration starts");
        using (var collision = new Library.Transfer(src, target, new Dictionary<string, string>(map) { [@"D:\Other"] = mount }))
        {
            Reject<InvalidOperationException>(() => collision.Publish(new HashSet<string> { row.Key }));
            check(collision.Tracks.All(p => p.Problem == "Collision"), "colliding roots cannot merge identities");
        }
        using (var stale = new Library.Transfer(src, target, map))
        {
            File.AppendAllText(audio, "changed");
            Reject<IOException>(() => stale.Publish(new HashSet<string> { row.Key }));
            check(!Directory.Exists(target), "changed media blocks stale approval");
        }
        for (int i = 0; i < 2; i++)
        {
            var dest = Path.Combine(root, "copy" + i);
            using var review = new Library.Transfer(src, dest, map);
            check(review.Tracks.Count == 2 && review.Tracks.Count(p => p.Problem == null) == 1 &&
                review.Events == 1 && review.Intervals == 2, "dry-run counts and unresolved path");
            review.Publish(new HashSet<string> { row.Key });
            Reject<InvalidDataException>(() => new Library(dest, portable: false));
            var copy = new Library(dest, portable: true);
            using (var audit = db.CreateCommand())
            {
                audit.CommandText = "ATTACH DATABASE $path AS replica";
                audit.Parameters.AddWithValue("$path", Path.Combine(dest, "library.db"));
                audit.ExecuteNonQuery();
                foreach (var table in new[] { "songs", "moves", "history", "events", "settings" })
                {
                    string filter = table == "settings" ? " WHERE key NOT IN ('share','archive','live')" : "";
                    var original = $"SELECT * FROM main.{table}{filter}";
                    var replica = $"SELECT * FROM replica.{table}";
                    audit.CommandText = $"SELECT NOT EXISTS({original} EXCEPT {replica}) AND NOT EXISTS({replica} EXCEPT {original})";
                    check((long)audit.ExecuteScalar()! == 1, $"exact snapshot rows in {table}");
                }
                audit.CommandText = "DETACH DATABASE replica";
                audit.ExecuteNonQuery();
            }
            var tracks = copy.Load();
            var song = tracks.Single(s => s.Id == row.Key);
            check(song.Path == audio && !song.Missing && tracks.Single(s => s.Id == other.Key).Missing &&
                song.Title == "Local" && song.Release == "edition" && File.ReadAllText(song.Cover) == "fixture"
                && song.Cover.StartsWith(dest), "approved location, offline row, edition, display title and artwork");
            check(song.Plays == 10 && song.Recent == 123456 && !copy.Complete(row.Key, "listen", 1)
                && copy.Links().SequenceEqual(source.Links()) && copy.Get("home", "") == "layout"
                && !copy.Get("share", false) && Mix.Read(copy).Single().Keys.SequenceEqual([row.Key, other.Key, row.Key]),
                "exact event, counts, accepted and rejected moves, settings and duplicate playlist positions");
            int OfflineCount() => Availability.Missing(tracks.ToArray(), default).GetAwaiter().GetResult().Count;
            check(copy.Complete(row.Key, "duration", 234567, 3.125) &&
                !copy.Complete(row.Key, "duration", 234568, 90) &&
                copy.Load().Single(s => s.Id == row.Key) is { Seconds: 3.125, Plays: 11, Title: "Local" },
                "measured duration is atomic with one unique event and keeps display metadata");
            File.Move(audio, audio + ".away");
            check(OfflineCount() == 2 && copy.Load().Count == 2, "disconnect retains records");
            File.Move(audio + ".away", audio);
            check(OfflineCount() == 1, "remount restores availability");
            Reject<IOException>(() => new Library.Transfer(src, dest, map).Dispose());
        }
        check(source.Get("share", false) && source.Load().Single(s => s.Id == row.Key).Path == row.SourceUrl,
            "source remains independent");
        c.CommandText = "PRAGMA user_version=42";
        c.ExecuteNonQuery();
        Reject<InvalidDataException>(() => new Library(src, portable: false));
        c.CommandText = "PRAGMA user_version";
        check((long)c.ExecuteScalar()! == 42, "future schema refused without downgrade");
    }
}
