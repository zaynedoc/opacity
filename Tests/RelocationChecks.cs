using Opal;
using System.IO;

internal static class RelocationChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, "moves-" + Guid.NewGuid())).FullName;
        var lib = new Library(dir);
        var source = Directory.CreateDirectory(Path.Combine(dir, "old")).FullName;
        var target = Directory.CreateDirectory(Path.Combine(dir, "new")).FullName;
        string old = Path.Combine(source, "song.wav"), path = Path.Combine(target, "song.wav");
        SilentFixture.WriteSilence(old, 2);
        lib.Import("", false, source, _ => { });
        var track = lib.Load().Single();
        lib.Complete(track.Id, "play", DateTime.UtcNow.Ticks);
        lib.Put("metadata", new Dictionary<string, Dictionary<string, string>>
        {
            [track.Id] = new() { ["Display title"] = "Local name", ["Release ID"] = "local-release" }
        });
        lib.Put("wmpLists", new Dictionary<string, string[]> { ["Imported"] = [track.Id, track.Id] });
        var bytes = File.ReadAllBytes(old);
        File.Move(old, path);
        var unavailable = await Availability.Missing([track, track, new Song()], default);
        check(unavailable.SetEquals([old, ""]), "deduplicate unavailable paths and include unresolved playlist entries");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        try
        {
            await Availability.Missing([track], stop.Token);
            throw new Exception("Cancelled check continued");
        }
        catch (OperationCanceledException) { }

        string duplicate = Path.Combine(Directory.CreateDirectory(Path.Combine(target, "copy")).FullName, "song.wav");
        File.Copy(path, duplicate);
        var choices = lib.FindMoves([track, track], target, default);
        check(choices.Length == 2 && lib.Links().Count == 0 && lib.Load().Count == 1, "review ambiguous paths without importing or relinking");
        try
        {
            lib.ConfirmMoves(choices);
            throw new Exception("Conflicting matches accepted");
        }
        catch (InvalidOperationException) { }
        File.Move(path, old);
        var choice = choices.Single(m => m.To.Path == path);
        try
        {
            lib.ConfirmMoves([choice]);
            throw new Exception("Stale match accepted");
        }
        catch (IOException) { }
        check(lib.Links().Count == 0 && (await Availability.Missing([track], default)).Count == 0, "restored original invalidates stale review");
        File.Move(old, path);
        lib.ConfirmMoves([choice]);
        var linked = new Library(dir).Load().Single();
        check(linked.Path == path && linked.Plays == 1 && linked.Title == "Local name" &&
            linked.Release == "local-release" && !linked.Missing && File.ReadAllBytes(path).SequenceEqual(bytes),
            "relink preserves listens, titles, release metadata and audio bytes");
        string third = Path.Combine(Directory.CreateDirectory(Path.Combine(dir, "third")).FullName, "song.wav");
        File.Move(path, third);
        var next = lib.FindMoves([linked], Path.GetDirectoryName(third)!, default);
        lib.ConfirmMoves(next);
        var aliases = lib.Links().ToDictionary(x => x.Old, x => x.New);
        var final = lib.Load().Single();
        check(final.Plays == 1 && final.Path == third && Mix.Read(lib).Single().Keys
            .Select(k => Library.Canonical(k, aliases)).SequenceEqual([final.Id, final.Id]),
            "two moves retain duplicate imported playlist entries");
        lib.Link(track.Id, false);
        check(lib.Load().Count == 2 && lib.FindMoves([track], target, default).Length == 0,
            "manual recovery respects undo and previous decisions");
        lib.Link(track.Id, true);
        check(lib.Load().Single().Plays == 1, "restore match keeps listening history");
    }
}
