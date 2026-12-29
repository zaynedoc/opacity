using Opal;
using System.IO;
using System.Text.Json;

internal static class ReleaseFixtures
{
    public static void Create(string root)
    {
        root = Path.GetFullPath(root);
        if (Directory.Exists(root)) throw new IOException("Expected a new fixture directory.");
        var player = new Library(Path.Combine(root, "player"));
        var audio = Directory.CreateDirectory(Path.Combine(player.Root, "audio")).FullName;
        foreach (string name in new[] { "first.wav", "second.wav" })
            SilentFixture.WriteSilence(Path.Combine(audio, name), 2);
        player.Import("", false, audio, _ => { });

        // A mix of local and unavailable files exercises both playback and history-only rows.
        var archive = Directory.CreateDirectory(Path.Combine(root, "archive")).FullName;
        var snapshots = Directory.CreateDirectory(Path.Combine(archive, "snapshots")).FullName;
        var rows = Enumerable.Range(0, 5000).Select(i =>
        {
            string path = Path.Combine(archive, $"{i:D4}.wav");
            if (i < 100) SilentFixture.WriteSilence(path, 1);
            return new SourceRow(path, i == 0 ? "Dramaturgy ドラマツルギー" : $"Track {i:D4}",
                $"Event {i / 100}", $"Album {i / 25:D3}", "1", 2);
        }).ToArray();
        var start = new DateTimeOffset(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);
        for (int day = 0; day < 2; day++)
        {
            var snapshot = new Snapshot(start.AddDays(day), rows.Select(r => r with { PlayCount = r.PlayCount + day }).ToArray());
            File.WriteAllBytes(Path.Combine(snapshots, $"{day}.json"), JsonSerializer.SerializeToUtf8Bytes(snapshot));
        }
        var db = new Library(Path.Combine(root, "library"));
        db.Import(archive, false, "", _ => { });
        db.Import(archive, false, "", _ => { });
        var songs = db.Load();
        if (songs.Count != rows.Length || songs.Count(s => !s.Missing) != 100 || songs.Sum(s => s.Plays) != 15000)
            throw new InvalidDataException("Unexpected library after repeated import.");
        db.Put("mixes", new[] { new Mix { Name = "Sample", Keys = rows.Take(100).Select(r => r.Key).ToList() } });
    }
}
