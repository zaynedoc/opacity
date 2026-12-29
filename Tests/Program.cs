using Opal;
if (args is ["--verify-transfer", var fixture, var sandbox])
{
    await LinuxProfileChecks.Run(fixture, sandbox);
    return;
}
if (args is ["--prepare-release", var root])
{
    ReleaseFixtures.Create(root);
    return;
}
Action<ImportData, Action<string>>? liveReader = null;
#if WMPL
if (OperatingSystem.IsWindows()) liveReader = WmplReader.ReadLive;
#endif
var lib = new Library(args[0], liveReader);
void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("OK " + name); }
if (args.Length > 1)
{
    Console.WriteLine(lib.Import(args[1], args.Contains("live"), "", s => { if (s.Contains("500")) Console.WriteLine(s); }));
    var tracks = lib.Load();
    Console.WriteLine($"tracks {tracks.Count}, plays {tracks.Sum(x => x.Imported)}, missing {tracks.Count(x => x.Missing)}, covers {tracks.Count(x => x.Cover.Length > 0)}, albums {tracks.Select(x => x.AlbumKey).Distinct().Count()}, moves {lib.Links().Count}, playlists {lib.Get("wmpLists", new Dictionary<string, string[]>()).Count}");
    if (!args.Contains("live"))
    {
        Check(tracks.Count == 1599 && tracks.Sum(x => x.Imported) == 9832, "archive totals");
        Check(lib.Links().Count == 492, "move detection");
        var old = lib.Links()[0].Old;
        lib.Link(old, false);
        var song = tracks.First(x => x.Title == "Clark");
        lib.Complete(song.Id, "one", DateTime.UtcNow.Ticks);
        Check(!lib.Complete(song.Id, "one", DateTime.UtcNow.Ticks), "deduplicate");
        lib.Import(args[1], false, "", _ => { });
        Check(lib.Load().First(x => x.Id == song.Id).Plays == 61, "refresh");
        Check(!lib.Links().Single(x => x.Old == old).Accepted, "remember undo");
        lib.Link(old, true);
        try
        {
            lib.Import("missing-folder", false, "", _ => { });
        }
        catch (System.IO.DirectoryNotFoundException) { }
        Check(lib.Load().Sum(x => x.Plays) == 9833, "preserve on failure");
    }
}
var temp = System.IO.Directory.CreateTempSubdirectory("opacity-tests-").FullName;
var store = new Library(temp);
var snapshots = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(temp, "snapshots"));
var missing = new SourceRow(System.IO.Path.Combine(temp, "unmounted", "test.mp3"), "Unavailable", "Artist", "Album", "62", 17);
var snapshot = new Snapshot(DateTimeOffset.UtcNow, [missing]);
System.IO.File.WriteAllText(System.IO.Path.Combine(snapshots.FullName, "sample.json"), System.Text.Json.JsonSerializer.Serialize(snapshot));
store.Import(temp, false, "", _ => { });
var unavailableTrack = new Library(temp).Load().Single();
Check(unavailableTrack.Missing && unavailableTrack.Plays == 17 && unavailableTrack.Cover == "", "unavailable media preserves counts with no cover");
store.Put("wmpLists", new Dictionary<string, string[]> { { "Source", ["a", "b", "b"] } });
var picks = new RowSelection();
picks.Toggle(3, false);
picks.Toggle(1, false);
picks.Toggle(2, true);
Check(picks.Rows.SequenceEqual([1, 2, 3]), "range selection preserves display order");
picks.Toggle(2, false);
Check(picks.Rows.SequenceEqual([1, 3]), "individual duplicate occurrences can be deselected");
picks.All(5);
Check(picks.Rows.SequenceEqual([0, 1, 2, 3, 4]), "select all includes offscreen rows");
Check(Mix.Unique(["a", "a"], ["b", "a", "c", "b"]).SequenceEqual(["b", "c"]), "skip incoming and existing duplicates in order");
var block = new Mix { Keys = ["x", "a", "x", "b", "c"] };
var positions = new RowSelection();
positions.Toggle(0, false);
positions.Toggle(2, false);
block.MoveSelected(positions, 0, 3);
Check(block.Keys.SequenceEqual(["a", "b", "x", "x", "c"]), "move checked duplicates down together");
positions = new RowSelection();
positions.Toggle(2, false);
positions.Toggle(4, false);
block.MoveSelected(positions, 4, 0);
Check(block.Keys.SequenceEqual(["x", "c", "a", "b", "x"]), "move nonadjacent checked rows up in original order");
var set = Mix.Read(store);
var mix = set.Single();
mix.Append(["b", "c", "c"], false);
Check(string.Join(",", mix.Keys) == "a,b,b,c", "skip duplicates and retain original duplicates");
mix.Append(["b", "c"], true);
mix.Move(0, 4);
mix.Description = "Playlist notes";
mix.Cover = "favorite.png";
mix.Name = "Retitled";
store.Put("mixes", set);
var queue = mix.Keys.ToList();
queue.Clear();
store.Put("wmpLists", new Dictionary<string, string[]> { { "Source", ["updated"] } });
mix = Mix.Read(new Library(temp)).Single();
Check(string.Join(",", mix.Keys) == "b,b,c,b,a,c" && mix.Name == "Retitled" && mix.Cover == "favorite.png" && mix.Description == "Playlist notes", "queue independence, keep duplicates, edits after refresh and restart");
var first = new Song { AlbumArtist = "A", Album = "1", Release = "edition" };
var extra = new Song { AlbumArtist = "A", Album = "1" };
Song.GroupExtensions([first, extra]);
Check(first.AlbumKey == extra.AlbumKey && extra.Release == "", "bonus track grouping without retagging");
var alt = new Song { AlbumArtist = "A", Album = "1", Release = "other" };
Check(first.AlbumKey != alt.AlbumKey, "separate editions");
var segments = new Listen();
segments.Sample(1);
segments.Sample(2);
segments.Seek(0);
segments.Sample(1);
segments.Sample(2);
segments.Seek(6);
Check(!segments.Finish(6, true), "no double credit for replayed segments");
var fake = new TestStatus();
var prefs = new AssetsConfig("123456789", [new Mapping("Performer", "Box", "shared")]);
var demo = new Song { AlbumArtist = "Performer", Album = "Box", Artist = "Performer", Title = "テスト", Original = "test" };
System.IO.File.WriteAllText(System.IO.Path.Combine(temp, "desktop-settings.json"), """
    {"DiscordRpc":{"ApplicationId":"123456789","AlbumArtMappings":[
      {"AlbumArtist":"The Artist","AlbumTitle":"Box","AssetKey":"old"},
      {"AlbumArtist":" The  Artist ","AlbumTitle":" BOX ","AssetKey":" NEW "},
      {"AlbumArtist":"The Artist","AlbumTitle":"Box","AssetKey":" "}]}}
    """);
var wrap = AssetsConfig.Read(temp);
var compilation = new Song { AlbumArtist = "the artist", Album = "Box", Artist = "Guest" };
Check(wrap.AlbumArtMappings.Length == 1 && wrap.Artwork(compilation) == "new", "Wrap import normalizes album identity and keeps the last valid key");
compilation.AlbumArtist = "Another Artist";
compilation.Artist = "The Artist";
Check(wrap.Artwork(compilation) == "wmp_empty", "same title and guest artist do not leak another album's artwork");
compilation.AlbumArtist = "";
Check(wrap.Artwork(compilation) == "new", "missing album artist falls back to track artist");
Check(Mapping.KeyFromInput(" Bunka.PNG ") == "bunka" && Mapping.KeyFromInput("album.v2") == "album.v2"
    && Mapping.KeyFromInput(@"C:\Pictures\cover.jpg") == "" && Mapping.KeyFromInput("https://example.org/image") == "", "Discord filename, exact key and invalid paths");
var updated = prefs.Save(new Mapping(" performer  ", "BOX", "replacement"));
var otherApp = updated.ForApplication(store, "123456780");
Check(otherApp.Artwork(demo) == "wmp_empty" && otherApp.ForApplication(store, prefs.ApplicationId).Artwork(demo) == "replacement", "switching Discord applications preserves separate mappings");
var cleared = updated.Remove(Mapping.For(demo));
store.Put("discord", cleared);
var reloaded = store.Get("discord", prefs);
Check(reloaded.AlbumArtMappings.Length == 0 && !reloaded.CanImport, "deleting the final mapping survives restart without automatic reimport");
using (var presence = new Presence(_ => fake))
{
    presence.Update(prefs, true, demo, true, 32);
    Check(fake.Data?.Details == demo.Title && fake.Data.Assets.LargeImageKey == "shared" && fake.Data.Timestamps.Start != null, "Discord playing, elapsed time and mapping");
    presence.Update(prefs, true, demo, false, 32);
    Check(fake.Data?.State.Contains("Paused") == true && fake.Data.Timestamps.Start == null, "Discord paused");
    presence.Update(updated, true, demo, false, 32);
    Check(updated.AlbumArtMappings.Length == 1 && fake.Data?.Assets.LargeImageKey == "replacement", "editing artwork refreshes the same paused track");
    presence.Update(cleared, true, demo, false, 32);
    Check(fake.Data?.Assets.LargeImageKey == "wmp_empty", "removing artwork refreshes the same paused track");
    demo.Album = "Unmapped";
    presence.Update(prefs, true, demo, true, 1);
    Check(fake.Data?.Assets.LargeImageKey == "wmp_empty", "Discord artwork fallback");
    presence.Update(prefs, false, demo, true, 1);
    Check(fake.Data == null, "Discord cleared");
}
using (var unavailable = new Presence(_ => throw new InvalidOperationException())) unavailable.Update(prefs, true, demo, true, 0);
Console.WriteLine("OK Discord unavailable");
var half = new Listen();
half.Seek(2);
half.Sample(3);
half.Sample(4);
Check(half.Finish(4, true) && !half.Finish(4, true), "50% once");
var less = new Listen();
less.Seek(2.1);
less.Sample(4);
Check(!less.Finish(4, true), "under half");
var skip = new Listen();
skip.Sample(2);
Check(!skip.Finish(4, false), "manual skip");
if (args.Length == 1 && System.IO.Directory.Exists(System.IO.Path.Combine(args[0], "audio"))) Console.WriteLine(lib.Import("", false, System.IO.Path.Combine(args[0], "audio"), _ => { }));
if (args.Length == 1 && System.IO.Directory.Exists(System.IO.Path.Combine(args[0], "audio")))
{
    foreach (var ext in new[] { "flac", "mp3" })
    {
        var src = System.IO.Path.Combine(args[0], "audio", "test." + ext);
        if (!System.IO.File.Exists(src))
            continue;
        var dir = System.IO.Directory.CreateTempSubdirectory("opacity-tags-").FullName;
        var file = System.IO.Path.Combine(dir, "demo." + ext);
        System.IO.File.Copy(src, file);
        var db = new Library(dir);
        db.Import("", false, dir, _ => { });
        var draft = new AlbumEdit(db.Load().ToArray());
        draft.Read();
        draft.Rows[0]["Display title"] = "Local name";
        Tags.Save(db, draft.Changes());
        Check(db.Load().Single().Title == "Local name" && System.IO.File.ReadAllBytes(src).SequenceEqual(System.IO.File.ReadAllBytes(file)), ext + " display only");
        draft = new AlbumEdit(db.Load().ToArray());
        draft.Read();
        draft.Common["Date"] = "2017-12-13";
        draft.Common["Album"] = "Metadata test";
        draft.Rows[0]["Title"] = "テスト";
        draft.Common["Release ID"] = "432056c8-a2b8-48fd-bc01-3b5556763229";
        draft.Common["Catalog number"] = "TEST-7";
        draft.Common["Barcode"] = "4988004145841";
        System.IO.File.SetAttributes(file, System.IO.FileAttributes.ReadOnly);
        bool blocked = false;
        try
        {
            Tags.Save(db, draft.Changes());
        }
        catch (System.IO.IOException) { blocked = true; }
        System.IO.File.SetAttributes(file, System.IO.FileAttributes.Normal);
        Check(blocked && System.IO.File.ReadAllBytes(src).SequenceEqual(System.IO.File.ReadAllBytes(file)), ext + " read only");
        Tags.Save(db, draft.Changes());
        using var f = TagLib.File.Create(file);
        Check(f.Tag.Year == 2017 && f.Tag.Title == "テスト" && db.Load().Single().Title == "Local name", ext + " year and title verified");
    }
}
if (Environment.GetEnvironmentVariable("OPACITY_TEST_MB") is string cache)
{
    var mb = new MusicBrainz(cache);
    var matches = await mb.Disc("49HHV7Eb8UKF3aQiNmu1GR8vKTY-", default);
    Check(matches.Any(r => r.MatchedDisc == 1 && r.Count == "6"), "Disc ID query and medium position");
    var release = await mb.Lookup("432056c8-a2b8-48fd-bc01-3b5556763229", default);
    Check(release.Tracks.Length >= 10 && release.Catalog == "TEI-74", "MusicBrainz edition and tracks");
    var results = await mb.Search("", "", release.Barcode, default);
    Check(results.Any(r => r.Id == release.Id), "barcode result");
}
PortableChecks.Run(args[0], Check);
TransferChecks.Run(args[0], Check);
ArtworkChecks.Run(store, Check);
await MusicBrainzChecks.Run(args[0], Check);
await RelocationChecks.Run(args[0], Check);
ListeningChecks.Run(args[0], Check);
DiscChecks.Run(args[0]);
sealed class TestStatus : IStatus
{
    public DiscordRPC.RichPresence? Data;
    public void Clear() => Data = null;
    public void Dispose()
    {
    }
    public void Set(DiscordRPC.RichPresence data) => Data = data;
}
