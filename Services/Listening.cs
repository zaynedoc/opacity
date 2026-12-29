namespace Opal;

// Calendar boundaries are local and half-open, including the entire last selected day.
internal sealed record ListeningRange(string Mode, DateTime From, DateTime Until)
{
    public static readonly ListeningRange Lifetime = new("All time", DateTime.MinValue, DateTime.MaxValue);
    public static ListeningRange At(string mode, DateTime date)
    {
        var day = date.Date;
        var monday = day.AddDays(-((int)day.DayOfWeek + 6) % 7);
        var month = new DateTime(day.Year, day.Month, 1);
        var year = new DateTime(day.Year, 1, 1);
        return mode switch
        {
            "Day" => new(mode, day, day.AddDays(1)),
            "Week" => new(mode, monday, monday.AddDays(7)),
            "Month" => new(mode, month, month.AddMonths(1)),
            "Year" => new(mode, year, year.AddYears(1)),
            _ => Lifetime
        };
    }
    public static ListeningRange? Custom(string? from, string? through, DateTime today)
    {
        static bool Parse(string? text, out DateTime date) => DateTime.TryParseExact(text?.Trim(),
            "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        return Parse(from, out var first) && Parse(through, out var last) &&
            first.Year >= 1900 && first <= last && last <= today.Date
            ? new("Custom", first, last.AddDays(1)) : null;
    }

    public ListeningRange Shift(int direction) => Mode switch
    {
        "All time" => this,
        "Custom" => new(Mode, From.AddDays(direction * (Until - From).Days), Until.AddDays(direction * (Until - From).Days)),
        _ => At(Mode, direction < 0 ? From.AddDays(-1) : Until)
    };
    public bool Contains(DateTime? local) => this == Lifetime || local >= From && local < Until;
    public string Caption => Mode switch
    {
        "All time" => "All time",
        "Year" => From.ToString("yyyy"),
        "Month" => From.ToString("MMMM yyyy"),
        "Day" => From.ToString("MMM d, yyyy"),
        _ => From.ToString(From.Year == Until.AddDays(-1).Year ? "MMM d" : "MMM d, yyyy") + " – " + Until.AddDays(-1).ToString("MMM d, yyyy")
    };
}

internal sealed record ListenEntry(Song Track, long Count, DateTime? At, DateTime? Since = null)
{
    public double Seconds { get; init; } = Count * Track.Seconds;
    public string Key(string kind) => kind switch
    {
        "Albums" => Track.AlbumKey,
        "Artists" => Track.AlbumArtist,
        _ => Track.Id
    };
    public string Label(string kind) => kind switch
    {
        "Albums" => Track.Album,
        "Artists" => Track.AlbumArtist,
        _ => Track.Title
    };
}

internal sealed record ListeningLog(ListenEntry[] Entries, long Baseline)
{
    public static ListenEntry[] Scope(ListenEntry[] all, string detail)
    {
        int p = detail.IndexOf('/');
        return p < 0 ? all : all.Where(e => e.Key(detail[..p]) == detail[(p + 1)..]).ToArray();
    }

    public static ListenEntry[] Rank(ListenEntry[] entries, string kind, bool byTime)
    {
        if (kind == "History")
            return entries.Where(e => e.At.HasValue).OrderByDescending(e => e.At).ThenBy(e => e.Track.Title).ToArray();
        return entries.GroupBy(e => e.Key(kind))
            .Select(g => new ListenEntry(g.First().Track, g.Sum(e => e.Count), null) { Seconds = g.Sum(e => e.Seconds) })
            .OrderByDescending(e => byTime ? e.Seconds : e.Count).ThenBy(e => e.Label(kind)).ToArray();
    }
}

internal sealed partial class Library
{
    // Keep the first observation undated. Count only increases beyond the previous
    // high-water mark, including across accepted path changes and counter resets.
    public ListeningLog ReadListening(Song[] tracks)
    {
        var songs = tracks.ToDictionary(s => s.Id);
        var aliases = Links().Where(x => x.Accepted).ToDictionary(x => x.Old, x => x.New);
        var rows = new List<ListenEntry>();
        var previous = new Dictionary<string, (long Tick, long Peak)>();
        long baseline = 0;
        static DateTime Local(long tick) => new DateTime(tick, DateTimeKind.Utc).ToLocalTime();
        using var db = Open();
        Query(db, "SELECT id,utc FROM events ORDER BY utc", r =>
        {
            if (songs.TryGetValue(Canonical(r.GetString(0), aliases), out var s))
                rows.Add(new(s, 1, Local(r.GetInt64(1))));
        });

        // A snapshot can include two paths for one linked recording.
        var snapshot = new Dictionary<string, long>();
        long tick = 0;
        void Flush()
        {
            foreach (var (id, count) in snapshot)
            {
                var track = songs[id];
                if (previous.TryGetValue(id, out var last))
                {
                    if (count > last.Peak)
                        rows.Add(new(track, count - last.Peak, Local(tick), Local(last.Tick)));
                }
                else baseline += count;
                previous[id] = (tick, Math.Max(count, last.Peak));
            }
            snapshot.Clear();
        }
        Query(db, "SELECT id,utc,plays FROM history ORDER BY utc", r =>
        {
            long at = r.GetInt64(1);
            if (at != tick) { Flush(); tick = at; }
            var id = Canonical(r.GetString(0), aliases);
            if (songs.TryGetValue(id, out var s))
                snapshot[id] = Math.Clamp(r.GetInt64(2), snapshot.GetValueOrDefault(id), Math.Max(0, s.Imported));
        });
        Flush();
        var observed = rows.Where(e => e.Since.HasValue).GroupBy(e => e.Track.Id).ToDictionary(g => g.Key, g => g.Sum(e => e.Count));
        foreach (var s in tracks)
        {
            long unknown = s.Imported - observed.GetValueOrDefault(s.Id);
            if (unknown > 0) rows.Add(new(s, unknown, null));
        }
        return new(rows.ToArray(), baseline);
    }
}
