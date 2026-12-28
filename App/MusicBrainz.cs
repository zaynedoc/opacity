using System.Net.Http;
using System.Threading;


namespace Opal;

internal record Recording(int Disc, int Position, string Title, string Artist, string Id, string Isrc, double Seconds);
internal record Edition(string Id, string Title, string Artist, string Date, string Country, string Barcode, string Label,
    string Catalog, string Asin, string Group, string ArtistId, string Genre, string Format, string Count,
    string Variant, Recording[] Tracks, int MatchedDisc = 0);

internal sealed class MusicBrainz(string root, HttpClient? transport = null)
{
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(18), MaxResponseContentBufferSize = 12 * 1024 * 1024 };
    static readonly SemaphoreSlim gate = new(1, 1);
    static DateTime next;
    static MusicBrainz()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OpacityWrap/0.5.2 (https://github.com/zaynedoc/opacity)");
    }
    async Task<string> Get(string url, bool art, CancellationToken token, string? legacyUrl = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "MusicBrainz")).FullName;
        var path = Path.Combine(folder, SourceRow.Hash(url) + (art ? ".jpg" : ".json"));
        var fallback = legacyUrl == null ? null : Path.Combine(folder, SourceRow.Hash(legacyUrl) + ".json");
        await gate.WaitAsync(token);
        try
        {
            if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(7))
                return path;
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    var wait = next - DateTime.UtcNow;
                    if (wait > TimeSpan.Zero)
                        await Task.Delay(wait, token);
                    next = DateTime.UtcNow.AddMilliseconds(1100);
                    using var response = await (transport ?? client).GetAsync(url, token);
                    if ((int)response.StatusCode is 429 or 503)
                    {
                        var retry = response.Headers.RetryAfter;
                        var delay = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.Zero;
                        var seconds = Math.Max(2 << attempt, delay.TotalSeconds);
                        next = DateTime.UtcNow.AddSeconds(Math.Min(seconds, 12));
                        // Prefer usable cached metadata over making the user wait through an outage.
                        if (attempt < 2 && seconds <= 12 && !File.Exists(path) && !File.Exists(fallback))
                            continue;
                    }
                    response.EnsureSuccessStatusCode();
                    var bytes = await response.Content.ReadAsByteArrayAsync(token);
                    if (art)
                    {
                        if (bytes.Length < 8 || bytes[0] != 255 || bytes[1] != 216)
                            throw new InvalidDataException("No JPEG front cover available.");
                    }
                    else
                    using (JsonDocument.Parse(bytes))
                    {
                    }
                    string temp = path + "." + Guid.NewGuid() + ".tmp";
                    try
                    {
                        await File.WriteAllBytesAsync(temp, bytes, token);
                        File.Move(temp, path, true);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                    return path;
                }
            }
            catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or TaskCanceledException)
            {
                if (File.Exists(path)) return path;
                if (File.Exists(fallback)) return fallback;
                throw;
            }
        }
        finally { gate.Release(); }
    }
    static string S(JsonElement j, string key) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(key, out var p) ? p.ToString() : "";
    static JsonElement J(JsonElement j, string key) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(key, out var p) ? p : default;
    static JsonElement[] A(JsonElement j, string key) => J(j, key) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray().ToArray() : [];
    static string Credit(JsonElement j) => string.Concat(A(j, "artist-credit").Select(c => (S(c, "name") is { Length: > 0 } n ? n : S(J(c, "artist"), "name")) + S(c, "joinphrase")));
    internal static Edition Parse(JsonElement j)
    {
        var media = A(j, "media");
        var label = A(j, "label-info").FirstOrDefault();
        var tracks = new List<Recording>();
        foreach (var disc in media)
        {
            if (S(disc, "format").Contains("DVD") || S(disc, "format").Contains("Blu-ray"))
                continue;
            foreach (var t in A(disc, "tracks"))
            {
                var r = J(t, "recording");
                int.TryParse(S(t, "length"), out int ms);
                tracks.Add(new(int.TryParse(S(disc, "position"), out var d) ? d : 1, int.Parse(S(t, "position")), S(t, "title"),
                    Credit(t) is { Length: > 0 } a ? a : Credit(r), S(r, "id"), A(r, "isrcs").FirstOrDefault().ToString(), ms / 1000d));
            }
        }
        var group = J(j, "release-group");
        var genres = A(j, "genres").Concat(A(group, "genres")).OrderByDescending(x => int.TryParse(S(x, "count"), out int n) ? n : 0);
        return new(S(j, "id"), S(j, "title"), Credit(j), S(j, "date"), S(j, "country"), S(j, "barcode"),
            S(J(label, "label"), "name"), S(label, "catalog-number"), S(j, "asin"), S(group, "id"),
            S(J(A(j, "artist-credit").FirstOrDefault(), "artist"), "id"), S(genres.FirstOrDefault(), "name"),
            string.Join(" + ", media.Select(m => S(m, "format"))), string.Join(" + ", media.Select(m => S(m, "track-count"))),
            S(j, "disambiguation") is { Length: > 0 } v ? v : S(j, "status"), tracks.ToArray());
    }
    const string Api = "https://musicbrainz.org/ws/2/";
    const string Details = "recordings+artist-credits+labels+release-groups+isrcs+genres";
    public async Task<Edition[]> Disc(string id, CancellationToken token)
    {
        try
        {
            // A disc lookup supports release includes. Fetch tracks with the match so Use release
            // does not depend on a second request. Older previews cached just the album summary.
            var prefix = Api + "discid/" + Uri.EscapeDataString(id) + "?fmt=json&inc=";
            var path = await Get(prefix + Details + "&cdstubs=no", false, token,
                prefix + "artist-credits+labels+release-groups&cdstubs=no");
            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(path, token));
            return A(doc.RootElement, "releases").Select(release =>
            {
                var medium = A(release, "media").FirstOrDefault(m => A(m, "discs").Any(d => S(d, "id") == id));
                int.TryParse(S(medium, "position"), out int number);
                return Parse(release) with { MatchedDisc = number };
            }).ToArray();
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { return []; }
    }
    public async Task<Edition> Lookup(string id, CancellationToken token)
    {
        var path = await Get(Api + "release/" + Guid.Parse(id) + "?fmt=json&inc=" + Details, false, token);
        using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(path, token));
        return Parse(doc.RootElement);
    }
    public Task<string> Cover(string id, CancellationToken token) => Get("https://coverartarchive.org/release/" + Guid.Parse(id) + "/front-500", true, token);
    public async Task<Edition[]> Search(string artist, string title, string barcode, CancellationToken token)
    {
        if (Guid.TryParse(title, out _))
            return [await Lookup(title, token)];
        static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        var fields = new List<string>();
        if (artist != "")
            fields.Add("artist:" + Quote(artist));
        if (title != "")
            fields.Add("release:" + Quote(title));
        if (barcode != "")
            fields.Add("barcode:" + Quote(barcode));
        if (fields.Count == 0)
            throw new ArgumentException("Enter an artist, album, release ID or barcode.");
        var query = Uri.EscapeDataString(string.Join(" AND ", fields));
        try
        {
            var path = await Get(Api + "release/?fmt=json&limit=25&query=" + query, false, token);
            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(path, token));
            return A(doc.RootElement, "releases").Select(Parse).ToArray();
        }
        catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or TaskCanceledException)
        {
            var cached = new Dictionary<string, Edition>();
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "MusicBrainz"), "*.json"))
            {
                token.ThrowIfCancellationRequested();
                using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(file, token));
                if (!json.RootElement.TryGetProperty("media", out _))
                    continue;
                var r = Parse(json.RootElement);
                if (r.Artist.Contains(artist, StringComparison.OrdinalIgnoreCase) && r.Title.Contains(title, StringComparison.OrdinalIgnoreCase)
                    && (barcode == "" || r.Barcode == barcode))
                    cached[r.Id] = r with
                    {
                        Variant = "Cached release · " + r.Variant
                    };
            }
            if (cached.Count == 0)
                throw;
            return cached.Values.ToArray();
        }
    }
}
