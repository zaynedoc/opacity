using Opal;
using System.IO;

internal sealed class DiscChecks(AudioDisc disc) : IDiscReader
{
    public AudioDisc ReadTable() => disc;
    readonly List<int> sectors = [];
    public int FailAt = -1;
    readonly Random noise = new(42);
    public void Read(int start, int count, byte[] bytes)
    {
        sectors.AddRange(Enumerable.Range(start, count));
        if (start == FailAt) throw new IOException("Read failed");
        var payload = bytes.AsSpan(0, count * DiscTrack.BytesPerSector);
        if (start == 0) payload.Clear();
        else noise.NextBytes(payload);
    }
    static AudioDisc Table(params int[] offsets)
    {
        byte[] toc = new byte[4 + offsets.Length * 8];
        toc[2] = 1;
        toc[3] = (byte)(offsets.Length - 1);
        for (int i = 0; i < offsets.Length; i++)
        {
            int p = 4 + 8 * i;
            toc[p + 2] = (byte)(i == offsets.Length - 1 ? 0xaa : i + 1);
            toc[p + 5] = (byte)(offsets[i] / 4500);
            toc[p + 6] = (byte)(offsets[i] / 75 % 60);
            toc[p + 7] = (byte)(offsets[i] % 75);
        }
        return AudioDisc.Parse(toc);
    }
    public static void Run(string root)
    {
        void Check(bool ok, string test)
        {
            if (!ok) throw new Exception(test);
            Console.WriteLine("OK " + test);
        }
        var example = Table(150, 15363, 32314, 46592, 63414, 80489, 95462);
        Check(example.Id == "49HHV7Eb8UKF3aQiNmu1GR8vKTY-", "MusicBrainz disc ID " + example.Id);
        var cd = Table(150, 301, 377, 600);
        foreach (string format in new[] { "FLAC", "WAV" })
        {
            var reader = new DiscChecks(cd);
            var rip = new DiscRip("D:", cd, Path.Combine(root, format), format);
            rip.Selected[1] = false;
            rip.Album.Common["Album"] = "Test: Album";
            rip.Album.Common["Date"] = "2017-12-13";
            rip.Album.Common["Release ID"] = Guid.NewGuid().ToString();
            rip.Album.Rows[0]["Recording ID"] = Guid.NewGuid().ToString();
            rip.Album.Rows[0]["ISRC"] = "DEAAA1234567";
            rip.Album.Common["Album artist"] = "Artist";
            rip.Album.Rows[0]["Title"] = "Original";
            rip.Album.Rows[0]["Display title"] = "Local";
            var reports = new List<RipProgress>();
            var result = rip.Run(reader, default, reports.Add);
            Check(reader.sectors.SequenceEqual(Enumerable.Range(0, 151).Concat(Enumerable.Range(227, 223))) &&
                reports.Last().Overall == 1 && reports.First(r => r.Index == 1).Overall == 151d / 374, format + " audio boundaries and progress");
            var db = new Library(Path.Combine(root, format + "-db"));
            db.Import("", false, result.Folder, _ => {}, result.Titles);
            db.Import("", false, result.Folder, _ => {});
            var songs = db.Load();
            var first = songs.Single(s => s.Number == 1);
            using (var file = TagLib.File.Create(first.Path))
                Check(Tags.Read(file)["Disc ID"] == cd.Id && file.Tag.Title == "Original" && first.Title == "Local" &&
                    first.Release == rip.Album.Common["Release ID"] && Math.Abs(first.Seconds - 151d / 75) < .01 &&
                    file.Tag.MusicBrainzTrackId == rip.Album.Rows[0]["Recording ID"] && file.Tag.ISRC == "DEAAA1234567" &&
                    songs.Count == 2 && songs.Any(s => s.Number == 3), format + " tags and local titles after rescan");
            reader.FailAt = 227 + 16;
            try { rip.Run(reader, default, _ => {}); throw new Exception("read failure"); }
            catch (IOException e) when (e.Message == "Read failed") { }
            reader.FailAt = -1;
            using var stop = new CancellationTokenSource();
            try { rip.Run(reader, stop.Token, p => { if (p.Index == 1) stop.Cancel(); }); throw new Exception("cancel"); }
            catch (OperationCanceledException) { }
            try { rip.Run(new DiscChecks(example), default, _ => {}); throw new Exception("disc changed"); }
            catch (IOException) { }
            Check(Directory.GetDirectories(Path.GetDirectoryName(result.Folder)!).Length == 1 &&
                rip.Run(reader, default, _ => {}).Folder == result.Folder + " (2)", format + " cancellation, changed disc and collision");
        }
    }
}
