using Opal;

internal static class PortableChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var export = Path.Combine(root, "library.csv");
        var original = new Song { Title = "  =1+1", Artist = "Test, \"試験\"", Local = 3, Imported = 7, Missing = true };
        var snapshot = original.ExportCopy();
        original.Local++;
        Csv.Export(export, [snapshot], false);
        var text = File.ReadAllText(export);
        check(text.Contains("\"'  =1+1\"") && text.Contains("\"Test, \"\"試験\"\"\"") &&
            text.Contains("\"7\",\"3\",\"10\"") && text.TrimEnd().EndsWith("\"No\""),
            "CSV holds a consistent play snapshot, quotes, Unicode, formula defense and availability");
        try { Csv.Export(export, [original], false); throw new Exception("Replaced an existing file"); }
        catch (IOException) { }
        check(File.ReadAllText(export) == text && !Directory.EnumerateFiles(root, "*.tmp").Any(),
            "unapproved CSV replacement refused with no temporary residue");

        var q = new PlaybackQueue<string>();
        check(q.Advance(null, true) == null, "empty queue does not advance");
        q.Reset(["a"], ["b", "c", "b"], false);
        check(q.Peek("x", false) == "b" && q.Jump("x", 2) == "b" &&
            q.Past.SequenceEqual(["a", "x", "b", "c"]) && q.Upcoming.Count == 0,
            "jump preserves skipped occurrences");
        check(q.Advance("b", false) == null && q.Advance("b", true) == "a" &&
            q.Upcoming.SequenceEqual(["x", "b", "c", "b"]), "repeat wraps at original beginning");
        check(q.Previous("a", true) == "b" && q.Upcoming.Count == 0 &&
            q.Past.SequenceEqual(["a", "x", "b", "c"]), "previous wraps behind first track");
        q.Reset([], [], false);
        check(q.Advance("one", true) == "one" && q.Previous("one", false) == "one",
            "one track repeats without growing the queue");
        q.Reset([], ["x", "y", "z"], true);
        q.RestoreOrder();
        check(q.Upcoming.SequenceEqual(["x", "y", "z"]), "unshuffle restores queue order");
        q.Reset([], ["a", "b", "a", "c"], true);
        q.Upcoming.Add("d");
        q.Rebind(s => s.ToUpperInvariant());
        q.RestoreOrder();
        check(q.Upcoming.SequenceEqual(["A", "B", "A", "C", "D"]), "unshuffle restores interleaved duplicates across rescan");
        string[] source = ["a", "b", "b"];
        var first = q.StartShuffled(source);
        check(q.Upcoming.Append(first).Order().SequenceEqual(source) && source.SequenceEqual(["a", "b", "b"]),
            "playlist shuffle preserves occurrences and original list");

        var path = Path.Combine(root, "fake-wmpl");
        var row = new SourceRow(Path.Combine(path, "absent.wav"), "Title", "Artist", "Album", "4", 7);
        var db = new Library(path, (batch, _) =>
        {
            batch.Observe(new Snapshot(DateTimeOffset.UnixEpoch, [row]));
            batch.Playlists["Legacy"] = [row.Key, row.Key];
        });
        for (int i = 0; i < 2; i++) db.Import("", true, "", _ => { });
        check(db.Load().Single().Imported == 7 && Mix.Read(db).Single().Keys.SequenceEqual([row.Key, row.Key]),
            "injected legacy refresh remains idempotent with duplicate entries");
        try
        {
            new Library(path).Import("", true, "", _ => { });
            throw new Exception("Live import without a provider succeeded");
        }
        catch (PlatformNotSupportedException) { }
        check(db.Load().Single().Plays == 7, "unavailable live provider preserves history");
        var csv = Path.Combine(path, "tracks.csv");
        Csv.Export(csv, db.Load());
        check(File.ReadAllLines(csv).Length == 2, "portable CSV includes offline track");
    }
}
