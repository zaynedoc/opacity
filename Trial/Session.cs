using Microsoft.Data.Sqlite;
using System.Diagnostics;

namespace Opacity.Trial;

internal record Track(int Index, string Title, string Artist, string File)
{
    public string Format => Path.GetExtension(File)[1..].ToUpperInvariant();
    public string Album => $"Album {Index / 25:000}";
}

// Intentionally disposable. Neither production profiles nor arbitrary files are accepted.
internal sealed class Session : IDisposable
{
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory("opacity-trial-");
    string Connection => new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(root.FullName, "trial.db"), Pooling = false
    }.ToString();

    public List<Track> Tracks { get; } = [];
    public string EngineName { get; }
    public string[] Devices { get; } = Engine.OpticalDevices();
    public int FixtureCount { get; private set; }
    public int EndIndex { get; private set; } = 9;
    public int Index { get; private set; }
    public Track Current => Tracks[Index];
    public bool Paused { get; private set; }
    public bool Playing => audio != null && !Paused;
    public double Position { get; private set; }
    public double Duration { get; private set; }
    public int Completed { get; private set; }
    public int Volume { get; private set; } = 35;
    public long? TransitionMs { get; private set; }
    public double DecoderPosition => audio?.Position ?? 0;
    public bool Started => audio != null;
    readonly Stopwatch transition = new();
    IAudio? audio;
    Coverage coverage = new();
    string token = "";
    readonly int seconds;
    readonly bool testing;

    public Session(string name, bool testing)
    {
        EngineName = name;
        this.testing = testing;
        seconds = testing ? 4 : 30;
        Duration = seconds;
        if (testing) Volume = 0;
    }

    public void Seed()
    {
        string[] names = ["Dramaturgy ドラマツルギー", "Track 0001", "Track 0002"];
        string[] paths = new string[3];
        for (int i = 0; i < 3; i++)
        {
            var wave = Path.Combine(root.FullName, $"Sound {i} テスト #%.wav");
            WriteFixture(wave, i);
            paths[i] = wave;
            if (i == 0 || !testing) continue;
            var target = Path.ChangeExtension(wave, i == 1 ? ".flac" : ".mp3");
            using var ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg")
            {
                UseShellExecute = false, CreateNoWindow = true,
                ArgumentList = { "-v", "error", "-nostdin", "-i", wave, target }
            }) ?? throw new IOException("FFmpeg is required for --verify");
            ffmpeg.WaitForExit();
            if (ffmpeg.ExitCode != 0) throw new IOException("FFmpeg fixture generation failed");
            paths[i] = target;
        }
        FixtureCount = paths.Length;
        using (var db = Open())
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode=WAL;
                CREATE TABLE tracks(id INTEGER PRIMARY KEY,title TEXT,artist TEXT,file TEXT);
                CREATE TABLE events(token TEXT PRIMARY KEY,track INTEGER REFERENCES tracks(id),utc INTEGER);
                """;
            cmd.ExecuteNonQuery();
            using var tx = db.BeginTransaction();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO tracks VALUES ($i,$t,$a,$f)";
            foreach (var key in new[] { "$i", "$t", "$a", "$f" }) cmd.Parameters.AddWithValue(key, "");
            for (int i = 0; i < 5000; i++)
            {
                cmd.Parameters[0].Value = i;
                cmd.Parameters[1].Value = i < names.Length ? names[i] : $"Track {i:0000}";
                cmd.Parameters[2].Value = $"Event {i / 100}";
                cmd.Parameters[3].Value = paths[i % 3];
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
        using var reopened = Open();
        using var read = reopened.CreateCommand();
        read.CommandText = "SELECT * FROM tracks ORDER BY id";
        using var rows = read.ExecuteReader();
        while (rows.Read()) Tracks.Add(new(rows.GetInt32(0), rows.GetString(1), rows.GetString(2), rows.GetString(3)));
    }

    // A quiet, generated non-musical noise signal for manual testing. Automated runs use silence.
    void WriteFixture(string path, int seed)
    {
        const int rate = 44100;
        var random = new Random(seed);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + seconds * rate * 4); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4);
        w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(seconds * rate * 4);
        byte[] buffer = new byte[rate * 4];
        for (int s = 0; s < seconds; s++)
        {
            if (!testing && Program.Capture == null)
                for (int i = 0; i < buffer.Length; i += 2)
                    System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(i), (short)random.Next(-350,351));
            w.Write(buffer);
        }
    }

    SqliteConnection Open()
    {
        var db = new SqliteConnection(Connection);
        db.Open();
        return db;
    }

    public string VerifyDatabase()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode";
        if ((string?)cmd.ExecuteScalar() != "wal") throw new IOException("Expected WAL");
        cmd.CommandText = "PRAGMA integrity_check";
        if ((string?)cmd.ExecuteScalar() != "ok") throw new IOException("SQLite integrity failed");
        cmd.CommandText = "SELECT group_concat(track, ',') FROM (SELECT track FROM events ORDER BY rowid)";
        return cmd.ExecuteScalar() as string ?? "";
    }

    public void Reset()
    {
        Stop();
        Index = 0;
        EndIndex = 9;
        Duration = seconds;
        Position = 0;
    }

    public void Start(int index, bool advance = false)
    {
        if (audio == null) { transition.Reset(); TransitionMs = null; }
        Stop();
        Index = index;
        if (!advance) EndIndex = testing ? FixtureCount : Math.Min(Tracks.Count, index + 9);
        Duration = seconds;
        Position = 0;
        coverage = new();
        token = Guid.NewGuid().ToString("N");
        audio = Engine.Open(EngineName, Current.File, Volume);
    }

    public void Toggle()
    {
        if (audio == null) { Start(Index); return; }
        audio.Pause(!Paused);
        Paused = !Paused;
    }

    public void SetVolume(int value)
    {
        Volume = Math.Clamp(value, 0, 100);
        audio?.Volume(Volume);
    }

    public void Seek(double fraction)
    {
        if (audio == null) return;
        double target = Math.Clamp(fraction, 0, 1) * Duration;
        audio.Seek(target);
        coverage.Seek(target);
        Position = target;
    }

    public void Tick()
    {
        if (audio == null) return;
        if (audio.Error is string message) { Stop(); throw new IOException(message); }
        if (audio.Ended)
        {
            transition.Restart();
            if (coverage.Qualifies(Duration))
            {
                using var db = Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "INSERT OR IGNORE INTO events VALUES($token,$id,$utc)";
                cmd.Parameters.AddWithValue("$token", token);
                cmd.Parameters.AddWithValue("$id", Index);
                cmd.Parameters.AddWithValue("$utc", DateTime.UtcNow.Ticks);
                Completed += cmd.ExecuteNonQuery();
            }
            if (Index + 1 < EndIndex) Start(Index + 1, advance: true);
            else { Stop(); Position = 0; }
            return;
        }
        if (Paused) return;
        var duration = audio.Duration;
        if (duration > 0) Duration = duration;
        Position = audio.Position;
        if (transition.IsRunning && Position > 0)
        {
            TransitionMs = transition.ElapsedMilliseconds;
            transition.Stop();
        }
        coverage.Sample(Position);
    }

    public void Stop()
    {
        var old = audio;
        audio = null;
        Paused = false;
        old?.Dispose();
    }

    public void Dispose()
    {
        Stop();
        try { root.Delete(true); }
        catch (IOException ex) { Console.Error.WriteLine(ex.Message); }
    }
}

// Trial copy of the WPF unique-interval policy, kept separate until Phase 2.
internal sealed class Coverage
{
    readonly List<(double Start, double End)> spans = [];
    double start, position;
    public void Seek(double target)
    {
        if (position > start) spans.Add((start, position));
        start = position = target;
    }

    public void Sample(double p)
    {
        if (p < position - .3 || p > position + 2) Seek(p);
        else position = Math.Max(position, p);
    }

    public bool Qualifies(double duration)
    {
        if (duration <= 0) return false;
        if (duration - position < 1.1 && position > start) position = duration;
        Seek(duration);
        double total = 0, edge = 0;
        foreach (var span in spans.OrderBy(x => x.Start))
        {
            total += Math.Max(0, Math.Min(duration, span.End) - Math.Max(span.Start, edge));
            edge = Math.Max(edge, span.End);
        }
        return total >= duration / 2;
    }
}
