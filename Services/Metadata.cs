using System.Security.Cryptography;

using TagLib.Id3v2;
using XiphComment = TagLib.Ogg.XiphComment;
using Values = System.Collections.Generic.Dictionary<string, string>;
namespace Opal;

internal sealed class TrackEdit(Song song)
{
    public readonly Song Song = song;
    public readonly Values Original = new();
    public Values Fields = new();
    public long Stamp, Size;
    public string Error = "";
    public string this[string name] { get => Fields.GetValueOrDefault(name, ""); set => Fields[name] = value; }
    public void Read()
    {
        var info = new FileInfo(Song.Path);
        try
        {
            Stamp = info.LastWriteTimeUtc.Ticks;
            Size = info.Length;
            using var f = TagLib.File.Create(Song.Path);
            Fields = Tags.Read(f);
        }
        catch (Exception e) { Error = e.Message; Fields = new() { { "Album", Song.Album }, { "Album artist", Song.AlbumArtist }, { "Title", Song.Original }, { "Artist", Song.Artist }, { "Date", Song.Year }, { "Genre", Song.Genre }, { "Release ID", Song.Release } }; }
        Fields["Display title"] = Song.Title;
        Original.Clear();
        foreach (var p in Fields)
            Original[p.Key] = p.Value;
    }
}
internal record TagChange(TrackEdit Track, Values Changes)
{
    public bool FileEdit => Changes.Keys.Any(k => k != "Display title");
}
internal sealed class AlbumEdit(Song[] songs)
{
    public TrackEdit[] Rows = songs.Select(s => new TrackEdit(s)).ToArray();
    public static readonly string[] AlbumFields = ["Album", "Album artist", "Date", "Genre", "Label", "Catalog number", "Country", "Barcode", "ASIN", "Release ID", "Release group ID", "Album artist ID", "Disc ID"];
    public Values Common = new();
    public string Cover = "", Notice = "";
    public int Selected;
    public void Read()
    {
        foreach (var row in Rows)
            row.Read();
        foreach (var name in AlbumFields)
            Common[name] = Rows[0][name];
    }
    public TagChange[] Changes()
    {
        var result = new List<TagChange>();
        foreach (var row in Rows)
        {
            var changes = new Values();
            foreach (var pair in row.Fields)
                if (row.Original.GetValueOrDefault(pair.Key) != pair.Value)
                    changes[pair.Key] = pair.Value;
            foreach (var (key, value) in Common)
            {
                if (value == Rows[0].Original.GetValueOrDefault(key, "") || value == row[key])
                    continue;
                if (row.Song.GroupRelease != "" && key is not ("Album" or "Album artist" or "Genre"))
                    continue;
                if (key == "Disc ID" && row.Song.Disc != Rows[0].Song.Disc)
                    continue;
                changes[key] = value;
            }
            if (Cover != "" && row.Song.GroupRelease == "")
                changes["Artwork"] = Cover;
            if (changes.Count > 0)
                result.Add(new(row, changes));
        }
        return result.ToArray();
    }
    public void ApplyAlbumDetails(Edition edition)
    {
        void Put(string key, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                Common[key] = value;
        }
        Put("Album", edition.Title);
        Put("Album artist", edition.Artist);
        Put("Date", edition.Date);
        Put("Genre", edition.Genre);
        Put("Label", edition.Label);
        Put("Catalog number", edition.Catalog);
        Put("Country", edition.Country);
        Put("Barcode", edition.Barcode);
        Put("ASIN", edition.Asin);
        Put("Release ID", edition.Id);
        Put("Release group ID", edition.Group);
        Put("Album artist ID", edition.ArtistId);
    }
    public void Apply(Edition edition)
    {
        ApplyAlbumDetails(edition);
        int matched = 0;
        foreach (var group in Rows.Where(x => x.Song.GroupRelease == "").GroupBy(x => Math.Max(1, x.Song.Disc)))
        {
            var local = group.OrderBy(x => x.Song.Number).ToArray();
            var remote = edition.Tracks.Where(t => t.Disc == group.Key).OrderBy(t => t.Position).ToArray();
            if (local.Length != remote.Length || local.Select(x => x.Song.Number).Distinct().Count() != local.Length)
                continue;
            for (int i = 0; i < local.Length; i++)
            {
                var row = local[i];
                var t = remote[i];
                if (t.Position != i + 1 || (t.Seconds > 0 && row.Song.Seconds > 0 && Math.Abs(t.Seconds - row.Song.Seconds) > 5))
                    continue;
                if (t.Title != "")
                    row["Title"] = t.Title;
                if (t.Artist != "")
                    row["Artist"] = t.Artist;
                if (t.Id != "")
                    row["Recording ID"] = t.Id;
                if (t.Isrc != "")
                    row["ISRC"] = t.Isrc;
                matched++;
            }
        }
        Notice = $"{matched} of {Rows.Length} tracks matched. Review before saving.";
    }
}
internal static class Tags
{
    static string Extra(TagLib.File f, string name, string? value = null)
    {
        if (f.GetTag(TagLib.TagTypes.Xiph, false) is XiphComment vorbis)
        {
            if (value != null)
                vorbis.SetField(name, value);
            return vorbis.GetFirstField(name) ?? "";
        }
        if (f.GetTag(TagLib.TagTypes.Id3v2, false) is TagLib.Id3v2.Tag id3)
        {
            if (name == "DATE")
            {
                if (value != null)
                    id3.SetTextFrame("TDRC", value);
                return id3.GetTextAsString("TDRC") ?? "";
            }
            var frame = UserTextInformationFrame.Get(id3, name, TagLib.StringType.UTF8, value != null, true);
            if (value != null)
                frame.Text = [value];
            return frame?.Text.FirstOrDefault() ?? "";
        }
        return "";
    }
    public static Values Read(TagLib.File f)
    {
        var t = f.Tag;
        string date = Extra(f, "DATE");
        return new()
        {
            ["Album"] = t.Album ?? "",
            ["Album artist"] = t.JoinedAlbumArtists ?? "",
            ["Title"] = t.Title ?? "",
            ["Artist"] = t.JoinedPerformers ?? "",
            ["Date"] = date != "" ? date : t.Year > 0 ? t.Year.ToString() : "",
            ["Genre"] = t.JoinedGenres ?? "",
            ["Label"] = t.Publisher ?? "",
            ["Country"] = t.MusicBrainzReleaseCountry ?? "",
            ["ASIN"] = t.AmazonId ?? "",
            ["Catalog number"] = Extra(f, "CATALOGNUMBER"),
            ["Barcode"] = Extra(f, "BARCODE"),
            ["Release ID"] = t.MusicBrainzReleaseId ?? "",
            ["Release group ID"] = t.MusicBrainzReleaseGroupId ?? "",
            ["Album artist ID"] = t.MusicBrainzReleaseArtistId ?? "",
            ["Disc ID"] = t.MusicBrainzDiscId ?? "",
            ["Recording ID"] = t.MusicBrainzTrackId ?? "",
            ["ISRC"] = t.ISRC ?? ""
        };
    }
    public static void Write(TagLib.File f, Values changes)
    {
        var t = f.Tag;
        static string[] Parts(string value) => value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var (key, value) in changes)
        {
            switch (key)
            {
                case "Title":
                    t.Title = value;
                    break;
                case "Album":
                    t.Album = value;
                    break;
                case "Album artist":
                    t.AlbumArtists = Parts(value);
                    break;
                case "Artist":
                    t.Performers = Parts(value);
                    break;
                case "Genre":
                    t.Genres = Parts(value);
                    break;
                case "Label":
                    t.Publisher = value;
                    break;
                case "Country":
                    t.MusicBrainzReleaseCountry = value;
                    break;
                case "Release ID":
                    t.MusicBrainzReleaseId = value;
                    break;
                case "Release group ID":
                    t.MusicBrainzReleaseGroupId = value;
                    break;
                case "Album artist ID":
                    t.MusicBrainzReleaseArtistId = value;
                    break;
                case "Disc ID":
                    t.MusicBrainzDiscId = value;
                    break;
                case "Recording ID":
                    t.MusicBrainzTrackId = value;
                    break;
                case "ISRC":
                    t.ISRC = value;
                    break;
                case "ASIN":
                    t.AmazonId = value;
                    break;
                case "Catalog number":
                    Extra(f, "CATALOGNUMBER", value);
                    break;
                case "Barcode":
                    Extra(f, "BARCODE", value);
                    break;
                case "Date":
                    t.Year = value == "" ? 0 : uint.Parse(value[..4]);
                    Extra(f, "DATE", value);
                    break;
                case "Artwork":
                    var pic = new TagLib.Picture(value) { Type = TagLib.PictureType.FrontCover };
                    t.Pictures = new TagLib.IPicture[] { pic }.Concat(t.Pictures.Where(p => p.Type != TagLib.PictureType.FrontCover)).ToArray();
                    break;
            }
        }
        f.Save();
    }
    static string Payload(TagLib.File f)
    {
        long start = f.InvariantStartPosition, end = f.InvariantEndPosition;
        using var fs = File.OpenRead(f.Name);
        // TagLib's invariant range on FLAC includes the editable native metadata blocks.
        if (Path.GetExtension(f.Name).Equals(".flac", StringComparison.OrdinalIgnoreCase))
        {
            fs.Position = start;
            Span<byte> block = stackalloc byte[4];
            fs.ReadExactly(block);
            if (block.SequenceEqual("fLaC"u8))
            {
                do
                {
                    fs.ReadExactly(block);
                    fs.Position += (block[1] << 16) | (block[2] << 8) | block[3];
                } while ((block[0] & 128) == 0);
                start = fs.Position;
            }
        }
        if (start < 0 || end <= start || end > fs.Length)
            throw new InvalidDataException("Unable to isolate audio safely.");
        fs.Position = start;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[131072];
        while (fs.Position < end)
        {
            int n = fs.Read(buffer, 0, (int)Math.Min(end - fs.Position, buffer.Length));
            if (n <= 0)
                throw new EndOfStreamException();
            hash.AppendData(buffer, 0, n);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    public static void Save(Library db, TagChange[] batch)
    {
        string dir = Path.Combine(db.Root, "Backups", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        var staged = new List<(TrackEdit row, string temp, string backup)>();
        int replaced = 0;
        void Check(TrackEdit row)
        {
            var info = new FileInfo(row.Song.Path);
            if (row.Error != "" || !info.Exists || info.IsReadOnly || info.Length != row.Size || info.LastWriteTimeUtc.Ticks != row.Stamp)
                throw new IOException("Unavailable, read-only or changed since opening: " + info.Name);
        }
        try
        {
            foreach (var edit in batch)
            {
                var row = edit.Track;
                foreach (var (k, v) in edit.Changes)
                {
                    if (k == "Date" && v != "" && !DateTime.TryParseExact(v, ["yyyy", "yyyy-MM", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                        throw new InvalidDataException("Use YYYY, YYYY-MM or YYYY-MM-DD.");
                    if (k.EndsWith(" ID") && k != "Disc ID" && v != "" && !Guid.TryParseExact(v, "D", out _))
                        throw new InvalidDataException("Invalid " + k);
                }
                if (!edit.FileEdit)
                    continue;
                Check(row);
                string file = row.Song.Path, ext = Path.GetExtension(file);
                Directory.CreateDirectory(dir);
                var temp = Path.Combine(Path.GetDirectoryName(file)!, ".opacity-" + Guid.NewGuid() + ext);
                var backup = Path.Combine(dir, staged.Count.ToString("D3") + "-" + Path.GetFileName(file));
                File.Copy(file, temp);
                staged.Add((row, temp, backup));
                string audio;
                using (var f = TagLib.File.Create(temp))
                {
                    audio = Payload(f);
                    Write(f, edit.Changes);
                }
                using var test = TagLib.File.Create(temp);
                if (audio != Payload(test))
                    throw new InvalidDataException("Audio verification failed for " + Path.GetFileName(file));
                var read = Read(test);
                foreach (var (k, v) in edit.Changes)
                {
                    if (k == "Display title")
                        continue;
                    if (k == "Artwork" ? !test.Tag.Pictures.Any(p => p.Type == TagLib.PictureType.FrontCover && p.Data.Data.SequenceEqual(File.ReadAllBytes(v))) :
                        read[k] != v && (!(k is "Artist" or "Genre" or "Album artist") || read[k] != string.Join("; ", v.Split(';', StringSplitOptions.TrimEntries))))
                        throw new InvalidDataException($"Cannot verify {k} in {Path.GetFileName(file)}. No changes saved.");
                }
            }
            if (staged.Count > 0)
                File.WriteAllText(Path.Combine(dir, "files.json"), JsonSerializer.Serialize(staged.ToDictionary(x => Path.GetFileName(x.backup), x => x.row.Song.Path)));
            foreach (var (row, temp, backup) in staged)
            {
                Check(row);
                File.Copy(row.Song.Path, backup);
                Check(row);
                File.Replace(temp, row.Song.Path, null);
                replaced++;
            }
            db.CommitMetadata(batch);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception>();
            foreach (var (row, temp, backup) in staged.Take(replaced).Reverse())
                try
                {
                    File.Copy(backup, temp);
                    File.Replace(temp, row.Song.Path, null);
                }
                catch (Exception e) { errors.Add(e); }
            if (errors.Count > 0)
                throw new AggregateException("Recovery required. Originals are in " + dir, errors.Prepend(failure));
            throw;
        }
        finally { foreach (var item in staged) try { File.Delete(item.temp); } catch (IOException) { } }
    }
}
