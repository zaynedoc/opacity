using System.Text;
namespace Opal;

internal static class Csv
{
    static string Quote(string value)
    {
        var text = value.TrimStart();
        if (text.Length > 0 && "=+-@".Contains(text[0]))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
    public static void Export(string path, IEnumerable<Song> tracks, bool overwrite = true)
    {
        var temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temp, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("Display title,Original title,Artist,Album,Album artist,Genre,Year,Disc,Track,Duration (s),Imported plays,Opacity plays,Lifetime plays,MusicBrainz release,Available");
                foreach (var s in tracks)
                {
                    var values = new[]{s.Title,s.Original,s.Artist,s.Album,s.AlbumArtist,s.Genre,s.Year,s.Disc.ToString(),s.Number.ToString(),
                        s.Seconds.ToString("0.###",CultureInfo.InvariantCulture),s.Imported.ToString(),s.Local.ToString(),s.Plays.ToString(),s.Release,s.Missing?"No":"Yes"};
                    writer.WriteLine(string.Join(",", values.Select(Quote)));
                }
            }
            File.Move(temp, path, overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
