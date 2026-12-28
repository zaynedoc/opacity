using Opal;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

internal sealed class MusicBrainzChecks : HttpMessageHandler
{
    int requests;
    Func<HttpResponseMessage> respond = () => throw new InvalidOperationException("Unexpected request");
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        requests++;
        if (request.RequestUri is not { } url || !url.AbsolutePath.Contains("/discid/") ||
            !url.Query.Contains("recordings") || !url.Query.Contains("artist-credits"))
            throw new InvalidOperationException("Expected a disc lookup including track details.");
        return Task.FromResult(respond());
    }

    public static async Task Run(string root, Action<bool, string> check)
    {
        const string id = "test-disc";
        var path = Directory.CreateDirectory(Path.Combine(root, "disc-lookup")).FullName;
        using var handler = new MusicBrainzChecks();
        using var http = new HttpClient(handler);
        var mb = new MusicBrainz(path, http);
        var disc = new AudioDisc(id, Enumerable.Range(1, 9).Select(i => new DiscTrack(i, (i - 1) * 750, 750)).ToArray());
        var draft = new DiscRip("D:", disc, path, "FLAC").Album;
        var tracks = disc.Tracks.Select(t => new
        {
            position = t.Number, title = $"Title {t.Number}", length = 10000,
            recording = new { id = Guid.NewGuid(), isrcs = new[] { $"Code{t.Number}" } }
        }).ToArray();
        string Response(bool summary) => JsonSerializer.Serialize(new { releases = new[] { new
        {
            title = "Album", id = "11111111-1111-1111-1111-111111111111",
            media = new[] { new { position = 1, discs = new[] { new { id } }, tracks = summary ? null : tracks } }
        } } });
        handler.respond = () => handler.requests == 1 ? new(HttpStatusCode.ServiceUnavailable) :
            new(HttpStatusCode.OK) { Content = new StringContent(Response(false)) };
        var edition = (await mb.Disc(id, default)).Single();
        draft.Apply(edition);
        check(handler.requests == 2 && edition.MatchedDisc == 1 && draft.Rows[8]["Title"] == "Title 9" &&
            draft.Rows[0]["ISRC"] == "Code1" && draft.Rows.All(r => r["Recording ID"] != ""),
            "disc lookup retries a busy service and fills nine tracks without a release request");
        var cache = Path.Combine(path, "MusicBrainz");
        var full = Directory.GetFiles(cache, "*.json").Single();
        File.SetLastWriteTimeUtc(full, DateTime.UtcNow.AddDays(-9));
        handler.respond = () => throw new TaskCanceledException("Timeout");
        check((await mb.Disc(id, default)).Single().Tracks.Length == 9, "expired disc cache survives timeout");

        var old = new MusicBrainz(Path.Combine(path, "legacy"), http);
        var legacy = Directory.CreateDirectory(Path.Combine(path, "legacy", "MusicBrainz")).FullName;
        string url = $"https://musicbrainz.org/ws/2/discid/{id}?fmt=json&inc=artist-credits+labels+release-groups&cdstubs=no";
        File.WriteAllText(Path.Combine(legacy, SourceRow.Hash(url) + ".json"), Response(true));
        handler.respond = () => new(HttpStatusCode.ServiceUnavailable);
        var summary = (await old.Disc(id, default)).Single();
        draft.Common["Album"] = "";
        draft.Rows[0]["Title"] = "Manual";
        draft.Rows[0]["Display title"] = "Local";
        draft.ApplyAlbumDetails(summary);
        check(summary.MatchedDisc == 1 && summary.Tracks.Length == 0 && draft.Common["Album"] == "Album" &&
            draft.Common["Disc ID"] == id && draft.Rows[0]["Title"] == "Manual" && draft.Rows[0]["Display title"] == "Local",
            "legacy summary survives 503 and album-only preserves manual edits and disc ID");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { await old.Disc(id, cancelled.Token); throw new InvalidOperationException("Cancellation ignored."); }
        catch (OperationCanceledException) { check(true, "cancelled lookup does not apply cached details"); }
    }
}
