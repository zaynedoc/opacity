using System.Diagnostics;
using Opal;

namespace Opacity.Desktop;

internal static class Diagnostics
{
    public static void RequireNew(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Path.Exists(path))
            throw new IOException("Choose a new absolute diagnostic directory.");
        Directory.CreateDirectory(path);
    }

    public static void Seed(string root, bool sample)
    {
        var media = Directory.CreateDirectory(Path.Combine(root, "media")).FullName;
        var rows = Enumerable.Range(0, 5000).Select(i =>
        {
            string path = Path.Combine(media, $"{i:D4}.wav");
            if (i < 100) SilentFixture.WriteSilence(path, sample && i == 0 ? 40 : 1);
            return new SourceRow(path, i == 0 ? "Dramaturgy ドラマツルギー" : $"Track {i:D4}",
                $"Event {i / 100}", $"Album {i / 25:D3}", "1", 3);
        }).ToArray();
        var db = new Library(root, (data, _) =>
        {
            for (int day = 0; day < 2; day++)
            {
                var snap = new Snapshot(new DateTimeOffset(2025, 1, 1 + day, 12, 0, 0, TimeSpan.Zero),
                    rows.Select(x => x with { PlayCount = day + 2 }).ToArray());
                data.History.Add(snap);
                data.Observe(snap);
            }
        }, portable: true);
        db.Import("", true, "", _ => { });
        db.Put("mixes", new[] { new Mix { Name = "Sample", Keys = rows.Take(100).Select(x => x.Key).ToList() } });
    }

    public static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    public static void Verify(string root)
    {
        RequireNew(root);
        var folder = Directory.CreateDirectory(Path.Combine(root, "audio")).FullName;
        string first = Path.Combine(folder, "1.wav");
        SilentFixture.WriteSilence(first, 3);
        foreach (string file in new[] { "2.flac", "3.mp3" })
        {
            var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
            foreach (var arg in new[] { "-v", "error", "-nostdin", "-i", first, Path.Combine(folder, file) })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException("Fixture encoding failed");
        }
        int i = 0;
        foreach (var path in Directory.GetFiles(folder).Order())
        {
            using var file = TagLib.File.Create(path);
            file.Tag.Track = (uint)++i;
            file.Tag.Album = "Test album";
            file.Tag.AlbumArtists = ["Fixture"];
            file.Tag.Performers = ["Fixture"];
            file.Tag.Title = "Track " + i;
            file.Save();
        }
        var db = new Library(root, portable: true);
        db.Import("", false, folder, _ => { });
        var songs = db.Load().OrderBy(s => s.Number).ToArray();
        Check(songs.Length == 3 && songs.Select(s => s.AlbumKey).Distinct().Count() == 1, "import tagged WAV, FLAC and MP3 album");
        db.Put("mixes", new[] { new Mix { Name = "Duplicates", Keys = [songs[2].Id, songs[0].Id, songs[2].Id] } });
        using var player = new Player(db);
        player.SetVolume(0);
        void Until(Func<bool> done, int seconds = 15)
        {
            var elapsed = Stopwatch.StartNew();
            while (!done())
            {
                if (elapsed.Elapsed.TotalSeconds > seconds)
                    throw new TimeoutException($"{player.Current?.Title} {player.Position} / {player.Duration}, {player.Completions} completions");
                Thread.Sleep(75);
                player.Tick();
            }
        }
        Console.WriteLine($"Decoder {Engine.Default} on {Environment.OSVersion} / .NET {Environment.Version}");
        player.Play(songs);
        Until(() => player.Position > .4);
        player.Toggle();
        Check(!player.Playing && player.Active, "pause");
        player.Toggle();
        player.Next();
        player.Jump(0);
        player.Previous();
        Check(player.Current == songs[1], "skip, queue jump and previous");
        player.Shuffle();
        player.Shuffle();
        player.Clear();
        player.Seek(2.7);
        Until(() => !player.Active);
        Check(player.Completions == 0, "skip and under-half seek do not count");
        // Also exercise a known bad estimate when the local tag reader is accurate.
        songs[2].Seconds = 6;
        player.Play(songs);
        Until(() => !player.Active, 24);
        Check(player.Completions == 3 && songs.All(s => s.Local == 1), "complete ordered album");
        Check(db.Load().Single(s => s.Number == 3).Seconds is > 2.5 and < 3.6, "decoded duration corrects MP3 estimate");
        var playlist = Mix.Read(db).Single().Keys.Select(id => songs.Single(s => s.Id == id)).ToArray();
        player.Repeat = true;
        player.Play(playlist);
        Until(() => player.Completions == 6, 24);
        Check(player.Playing && player.Current == songs[2] && player.Upcoming.SequenceEqual(playlist.Skip(1)), "playlist with duplicates wraps in order");
        player.Repeat = false;
        player.Clear();
        Until(() => !player.Active);
        Check(player.Completions == 7, "repeat off ends after current track");
        player.Play(songs);
        Until(() => player.Position > .4);
        player.Stop();
        db.Import("", false, folder, _ => { });
        Reopen(root);
    }

    public static void Reopen(string root)
    {
        if (!File.Exists(Path.Combine(root, "library.db"))) throw new IOException("Missing diagnostic profile");
        var db = new Library(root, portable: true);
        var songs = db.Load().ToArray();
        var log = db.ReadListening(songs);
        Check(songs.Length == 3 && songs.Sum(s => s.Plays) == 7 && log.Entries.Length == 7 &&
            log.Entries.OrderBy(e => e.At).Select(e => e.Track.Number).SequenceEqual<uint>([1, 2, 3, 3, 1, 3, 3]) &&
            Mix.Read(db).Single().Keys.Count == 3, "reopen and reconcile seven exact ordered events after rescan and stop");
    }
}
