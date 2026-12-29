using Opal;
using System.IO;
using System.Text.Json;

internal static class ListeningChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var db = new Library(Path.Combine(root, "stats"));
        var folder = Directory.CreateDirectory(Path.Combine(db.Root, "snapshots")).FullName;
        var day = new DateTime(2024, 2, 29, 0, 0, 0, DateTimeKind.Local);
        var old = new SourceRow(Path.Combine(root, "old", "a.wav"), "A", "Artist", "Album", "30", 7);
        var moved = old with { SourceUrl = Path.Combine(root, "new", "a.wav") };
        var second = new SourceRow(Path.Combine(root, "b.wav"), "B", "Artist", "Album", "180", 0);
        void Snapshot(int i, SourceRow a, long b)
        {
            var snap = new Snapshot(day.AddDays(i).AddMinutes(5), [a, second with { PlayCount = b }]);
            File.WriteAllText(Path.Combine(folder, i + ".json"), JsonSerializer.Serialize(snap));
        }
        Snapshot(-1, old, 0);
        Snapshot(0, moved with { PlayCount = 9 }, 1);
        Snapshot(1, moved with { PlayCount = 3 }, 1);
        Snapshot(2, moved with { PlayCount = 10 }, 1);
        db.Import(db.Root, false, "", _ => {});
        db.Import(db.Root, false, "", _ => {});
        db.Complete(old.Key, "before", day.ToUniversalTime().Ticks - 1);
        db.Complete(moved.Key, "at", day.ToUniversalTime().Ticks);
        var tracks = db.Load().ToArray();
        var log = db.ReadListening(tracks);
        var all = log.Entries;
        check(tracks.Length == 2 && log.Baseline == 7 && all.Sum(e => e.Count) == 13 &&
            all.Sum(e => e.Count) == tracks.Sum(s => s.Plays), "reimport, moves and resets preserve lifetime totals");
        var today = ListeningRange.At("Day", day);
        var slice = all.Where(e => today.Contains(e.At)).ToArray();
        check(slice.Sum(e => e.Count) == 4 && slice.All(e => e.At != null) &&
            slice.Single(e => e.Count == 2).Since == day.AddDays(-1).AddMinutes(5), "local day, snapshot interval and midnight boundaries");
        check(ListeningRange.At("Week", day).From.DayOfWeek == DayOfWeek.Monday &&
            ListeningRange.At("Month", day).Shift(1).From == day.AddDays(1) &&
            ListeningRange.At("Year", day).Shift(-1).From.Year == 2023 &&
            new ListeningRange("Custom", day, day.AddDays(3)).Shift(-1).Until == day, "calendar ranges and leap day");
        check(ListeningLog.Rank(slice, "Tracks", false)[0].Track.Title == "A" &&
            ListeningLog.Rank(slice, "Tracks", true)[0].Track.Title == "B" &&
            ListeningLog.Rank(slice, "Albums", true).Single().Seconds == 270, "listens and weighted time rankings");
        check(ListeningLog.Scope(all, "Tracks/" + moved.Key).Sum(e => e.Count) == 12 &&
            ListeningLog.Rank(all, "History", false).Sum(e => e.Count) == 6, "track details and undated exclusion");
        var custom = ListeningRange.Custom("2024-02-28", "2024-02-29", day)!;
        check(custom.From == day.AddDays(-1) && custom.Until == day.AddDays(1) &&
            all.Where(e => custom.Contains(e.At)).Sum(e => e.Count) == 5 &&
            ListeningRange.Custom("1899-01-01", "2024-02-29", day) == null &&
            ListeningRange.Custom("2024-02-28", "2024-02-27", day) == null &&
            ListeningRange.Custom("2024-02-28", "2024-03-01", day) == null &&
            ListeningRange.Custom("2023-02-29", "2024-02-29", day) == null, "inclusive custom dates and invalid ranges");
        var activity = ListeningActivity.Build(all, today, false);
        check(activity.Unit == "Report hour" && activity.Bins.Length == 24 &&
            activity.Bins[0].Value == 4 && activity.Bins.Skip(1).All(b => b.Value == 0) &&
            ListeningActivity.Build(all, today, true).Bins.Sum(b => b.Value) == 270,
            "intervals assigned to report hour and weighted once");
        foreach (var range in new[] { custom, ListeningRange.At("Year", day), ListeningRange.Lifetime,
            ListeningRange.Custom("1900-02-15", "2024-02-29", day)!, ListeningRange.Custom("2023-12-15", "2024-02-29", day)! })
        {
            var bins = ListeningActivity.Build(all, range, false).Bins;
            check(bins.Length is > 0 and <= 31 && bins.Sum(b => b.Value) ==
                all.Where(e => e.At.HasValue && range.Contains(e.At)).Sum(e => e.Count) &&
                bins.All(b => b.Range.From >= range.From && b.Range.Until <= range.Until &&
                    b.Range.Until > b.Range.From), "bounded chart with no undated activity " + range.Caption);
        }
        db.Link(old.Key, false);
        var separate = db.Load().ToArray();
        check(db.ReadListening(separate).Entries.Any(e => e.Track.Id == old.Key && e.At != null), "undoing a move restores original events");
    }
}
