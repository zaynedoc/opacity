using Opal;

namespace Opacity.Desktop;

// The dispatcher owns all playback state. Each open gets an independent listener
// and decoder, so a late native callback cannot finish the following track.
internal sealed class Player(Library db) : IDisposable
{
    readonly PlaybackQueue<Song> queue = new();
    IAudio? audio;
    Listen attempt = new();
    bool paused;
    public Song? Current { get; private set; }
    public IReadOnlyList<Song> Upcoming => queue.Upcoming;
    public bool Active => audio != null;
    public bool Playing => audio != null && !paused;
    public bool Repeat { get; set; }
    public bool Shuffled { get; private set; }
    public bool Muted { get; private set; }
    public int Volume { get; private set; } = Math.Clamp((int)Math.Round(db.Get("volume", .35) * 100), 0, 100);
    public double Duration { get; private set; }
    public double Position { get; private set; }
    public int Revision { get; private set; }
    public int Completions { get; private set; }

    public void Rebind(Dictionary<string, Song> songs)
    {
        if (Current != null && songs.TryGetValue(Current.Id, out var current)) Current = current;
        queue.Rebind(track => songs.GetValueOrDefault(track.Id, track));
        Revision++;
    }

    public void Select(Song? song)
    {
        if (Active) return;
        Current = song;
        Duration = song?.Seconds ?? 0;
        Position = 0;
        Revision++;
    }

    public void Play(Song[] tracks, int start = 0, bool shuffle = false)
    {
        if ((uint)start >= tracks.Length) return;
        if (tracks[start].Missing) throw new IOException("This track is offline. Reconnect the folder and rescan.");
        Shuffled = shuffle;
        var available = tracks.Where(t => !t.Missing).ToArray();
        if (shuffle) Open(queue.StartShuffled(available));
        else
        {
            int index = tracks.Take(start).Count(t => !t.Missing);
            queue.Reset(available.Take(index), available.Skip(index + 1), false);
            Open(available[index]);
        }
    }

    void Open(Song track)
    {
        Stop();
        Select(track);
        attempt = new();
        if (track.Missing || string.IsNullOrEmpty(track.Path)) throw new IOException("Track unavailable.");
        audio = Engine.Open(Engine.Default, track.Path, Muted ? 0 : Volume);
    }

    public void Toggle()
    {
        if (audio == null)
        {
            if (Current != null) Open(Current);
            return;
        }
        audio.Pause(!paused);
        paused = !paused;
    }

    public void SetVolume(int value)
    {
        Volume = Math.Clamp(value, 0, 100);
        Muted = false;
        audio?.Volume(Volume);
    }

    public void Mute()
    {
        Muted = !Muted;
        audio?.Volume(Muted ? 0 : Volume);
    }

    public void Seek(double seconds)
    {
        if (audio == null || Duration <= 0) return;
        Position = Math.Clamp(seconds, 0, Duration);
        audio.Seek(Position);
        attempt.Seek(Position);
    }

    public void Tick()
    {
        if (audio == null) return;
        var ended = audio.Ended;
        if (audio.Error is string message)
        {
            Stop();
            throw new IOException(message);
        }
        if (paused) return;
        if (audio.Duration is > 0 and var length && double.IsFinite(length)) Duration = length;
        var p = audio.Position;
        if (double.IsFinite(p) && (!ended || p >= Position))
        {
            Position = p;
            attempt.Sample(p);
        }
        if (!ended) return;
        var song = Current!;
        Stop();
        if (attempt.Finish(Duration, natural: true))
        {
            long now = DateTime.UtcNow.Ticks;
            double? correction = Math.Abs(Duration - song.Seconds) >= 1 ? Duration : null;
            if (db.Complete(song.Id, attempt.Token, now, correction))
            {
                if (correction.HasValue) song.Seconds = correction.Value;
                song.Local++;
                song.Recent = now;
                Completions++;
            }
        }
        Next();
    }

    public void Next()
    {
        if (queue.Advance(Current, Repeat) is Song next) Open(next);
        else Stop();
    }

    public void Previous()
    {
        if (Position > 3) Seek(0);
        else if (queue.Previous(Current, Repeat) is Song prev) Open(prev);
    }

    public void Jump(int index)
    {
        if ((uint)index < Upcoming.Count) Open(queue.Jump(Current, index));
    }

    public void Add(Song track, bool first)
    {
        if (track.Missing) throw new IOException("Track unavailable.");
        if (Current == null) Select(track);
        else queue.Upcoming.Insert(first ? 0 : Upcoming.Count, track);
        Revision++;
    }

    public void Move(int index, int delta)
    {
        var items = queue.Upcoming;
        if ((uint)index >= items.Count) return;
        var track = items[index];
        if (delta != 0 && (uint)(index + delta) >= items.Count) return;
        items.RemoveAt(index);
        if (delta != 0) items.Insert(index + delta, track);
        Revision++;
    }

    public void Clear()
    {
        queue.Upcoming.Clear();
        Revision++;
    }

    public void Shuffle()
    {
        if (Shuffled) queue.RestoreOrder();
        else queue.Shuffle();
        Shuffled = !Shuffled;
        Revision++;
    }

    public void Stop()
    {
        var old = audio;
        audio = null;
        paused = false;
        Position = 0;
        Revision++;
        old?.Dispose();
    }

    public void Dispose() => Stop();
}
