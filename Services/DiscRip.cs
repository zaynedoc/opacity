using System.Security.Cryptography;
using System.Threading;
using CUETools.Codecs;
using CUETools.Codecs.FLAKE;

namespace Opal;

internal record RipProgress(int Index, double Track, double Overall, string Status);
internal record RipResult(string Folder, Dictionary<string, string> Titles);

internal sealed class DiscRip
{
    public readonly string Drive;
    public readonly AudioDisc Disc;
    public readonly AlbumEdit Album;
    public readonly bool[] Selected;
    public string Root, Format;
    public int[] Picks => Enumerable.Range(0, Selected.Length).Where(i => Selected[i]).ToArray();
    public string Folder => Path.Combine(Root, Component(Album.Common["Album artist"], "Unknown artist"),
        Component(Album.Common["Album"], "Audio CD " + Disc.Id[..8]));

    public DiscRip(string drive, AudioDisc disc, string root, string format)
    {
        Drive = drive;
        Disc = disc;
        Root = root;
        Format = format == "WAV" ? "WAV" : "FLAC";
        Selected = Enumerable.Repeat(true, disc.Tracks.Length).ToArray();
        Album = new AlbumEdit(disc.Tracks.Select(t => new Song
        {
            Number = (uint)t.Number, Disc = 1, Seconds = t.Seconds
        }).ToArray());
        foreach (string key in AlbumEdit.AlbumFields) Album.Common[key] = "";
        Album.Common["Disc ID"] = disc.Id;
        foreach (var row in Album.Rows) row["Title"] = $"Track {row.Song.Number:D2}";
    }

    static string Component(string text, string fallback)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = string.Concat(text.Select(c => invalid.Contains(c) ? '_' : c));
        if (clean.Length > 76) clean = clean[..(char.IsHighSurrogate(clean[75]) ? 75 : 76)];
        clean = clean.Trim().TrimEnd('.', ' ');
        if (clean.Length == 0) return fallback;
        if (System.Text.RegularExpressions.Regex.IsMatch(clean, @"^(CON|AUX|PRN|NUL|COM\d|LPT\d)(\.|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)) clean = "_" + clean;
        return clean;
    }

    public RipResult Run(IDiscReader drive, CancellationToken token, Action<RipProgress> progress)
    {
        var picks = Picks;
        if (picks.Length == 0) throw new InvalidOperationException("Select at least one track.");
        if (!Path.IsPathFullyQualified(Root)) throw new IOException("Choose a music folder.");
        var date = Album.Common["Date"];
        if (date != "" && !DateTime.TryParseExact(date, ["yyyy","yyyy-MM","yyyy-MM-dd"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _)) throw new InvalidDataException("Enter a year, YYYY-MM or YYYY-MM-DD.");
        foreach (var fields in picks.Select(i => Album.Rows[i].Fields).Append(Album.Common))
            foreach (var (key, value) in fields)
                if (key.EndsWith(" ID") && key != "Disc ID" && value != "" && !Guid.TryParseExact(value, "D", out _))
                    throw new InvalidDataException("Invalid " + key);
        void CheckDisc()
        {
            token.ThrowIfCancellationRequested();
            if (drive.ReadTable().Id != Disc.Id) throw new IOException("The disc changed. Insert the original CD and try again.");
        }
        CheckDisc();
        string destination = Folder;
        for (int n = 2; Directory.Exists(destination) || File.Exists(destination); n++)
            destination = Folder + $" ({n})";
        var stage = Path.Combine(Path.GetDirectoryName(destination)!, ".opacity-" + Guid.NewGuid().ToString("N"));
        var titles = new Dictionary<string, string>();
        int completed = 0, total = picks.Sum(i => Disc.Tracks[i].Sectors);
        Directory.CreateDirectory(stage);
        try
        {
            for (int n = 0; n < picks.Length; n++)
            {
                CheckDisc();
                int i = picks[n];
                var track = Disc.Tracks[i];
                var row = Album.Rows[i];
                string title = row["Title"] == "" ? $"Track {track.Number:D2}" : row["Title"];
                string file = $"{track.Number:D2} - {Component(title, "Track")}.{Format.ToLowerInvariant()}";
                var path = Path.Combine(stage, file);
                void Report(int sectors, string status) => progress(new(n, (double)sectors / track.Sectors,
                    (completed + sectors) / (double)total, status));
                byte[] digest = Encode(drive, track, path, token, sectors => Report(sectors, "Reading"));
                token.ThrowIfCancellationRequested();
                Report(track.Sectors, "Verifying");
                var fields = Album.Common.Where(p => p.Value.Length > 0).ToDictionary();
                fields["Title"] = title;
                fields["Album"] = fields.GetValueOrDefault("Album", "Audio CD " + Disc.Id[..8]);
                fields["Artist"] = row["Artist"] == "" ? fields.GetValueOrDefault("Album artist", "Unknown artist") : row["Artist"];
                foreach (var key in new[] { "Recording ID", "ISRC" })
                    if (row[key] != "") fields[key] = row[key];
                if (Album.Cover != "") fields["Artwork"] = Album.Cover;
                using (var output = TagLib.File.Create(path))
                {
                    output.Tag.Track = (uint)track.Number;
                    output.Tag.TrackCount = (uint)Disc.Tracks.Length;
                    output.Tag.Disc = row.Song.Disc;
                    Tags.Write(output, fields);
                }
                using (var check = TagLib.File.Create(path))
                    if (check.Tag.Title != title || check.Tag.Track != track.Number)
                        throw new InvalidDataException("Could not verify the saved track tags.");
                Verify(path, digest, token);
                titles.Add(Path.Combine(destination, file), row["Display title"]);
                completed += track.Sectors;
            }
            CheckDisc();
            token.ThrowIfCancellationRequested();
            Directory.Move(stage, destination);
            return new(destination, titles);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    const int Chunk = 16;
    static readonly AudioPCMConfig Pcm = new(16, 2, 44100);
    byte[] Encode(IDiscReader reader, DiscTrack track, string path, CancellationToken token, Action<int> report)
    {
        var bytes = new byte[DiscTrack.BytesPerSector * Chunk];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        report(0);
        token.ThrowIfCancellationRequested();
        // WAVWriter needs at least one buffer to create a valid header before Close.
        reader.Read(track.Start, Math.Min(Chunk, track.Sectors), bytes);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        IAudioDest writer = Format == "FLAC" ? new FlakeWriter(path, output, Pcm) { CompressionLevel = 5 } : new WAVWriter(path, output, Pcm);
        using ((IDisposable)writer)
        {
            // Let the seekable encoder finalize the count so closing a cancelled rip cannot mask the read error.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int read = 0; read < track.Sectors;)
            {
                int count = Math.Min(Chunk, track.Sectors - read);
                if (read != 0)
                {
                    token.ThrowIfCancellationRequested();
                    reader.Read(track.Start + read, count, bytes);
                }
                hash.AppendData(bytes, 0, count * DiscTrack.BytesPerSector);
                writer.Write(new AudioBuffer(Pcm, bytes, count * 588));
                read += count;
                if (watch.ElapsedMilliseconds >= 90) { report(read); watch.Restart(); }
            }
        }
        return hash.GetHashAndReset();
    }
    void Verify(string path, byte[] expected, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        IAudioSource reader = Format == "FLAC" ? new FlakeReader(path, null) : new WAVReader(path, null);
        using ((IDisposable)reader)
        {
            var buffer = new AudioBuffer(reader, 8192);
            while (reader.Read(buffer, 8192) > 0)
            {
                token.ThrowIfCancellationRequested();
                hash.AppendData(buffer.Bytes, 0, buffer.ByteLength);
            }
        }
        if (!hash.GetHashAndReset().SequenceEqual(expected))
            throw new InvalidDataException("Saved audio does not match the CD read. No files were imported.");
    }
}
