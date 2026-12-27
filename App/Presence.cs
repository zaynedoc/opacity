using DiscordRPC;
namespace Opal;

internal sealed record Mapping(string AlbumArtist, string AlbumTitle, string AssetKey)
{
    static string Clean(string text) => string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    public static Mapping For(Song song) => new Mapping(
        string.IsNullOrWhiteSpace(song.AlbumArtist) ? song.Artist : song.AlbumArtist, song.Album, "").Normalized();
    public Mapping Normalized() => new(Clean(AlbumArtist), Clean(AlbumTitle), AssetKey?.Trim().ToLowerInvariant() ?? "");
    internal string Identity => AlbumArtist + "\u001f" + AlbumTitle;
    public bool SameAlbum(Mapping other) =>
        string.Equals(AlbumArtist, other.AlbumArtist, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(AlbumTitle, other.AlbumTitle, StringComparison.OrdinalIgnoreCase);

    public static string KeyFromInput(string input)
    {
        string key = input.Trim().ToLowerInvariant();
        if (key.Length > 256 || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "";
        return Path.GetExtension(key) is ".png" or ".jpg" or ".jpeg" or ".webp"
            ? Path.GetFileNameWithoutExtension(key).Trim() : key;
    }
}
internal sealed record AssetsConfig(string ApplicationId, Mapping[] AlbumArtMappings, bool ArtworkManaged = false)
{
    public Mapping? Find(Mapping album) => AlbumArtMappings.LastOrDefault(album.SameAlbum);
    public string Artwork(Song song) => Find(Mapping.For(song))?.AssetKey ?? "wmp_empty";

    public AssetsConfig ForApplication(Library db, string id)
    {
        if (ApplicationId == id || ApplicationId == "") return this with { ApplicationId = id };
        // Keys belong to a specific Discord application. Preserve them when switching IDs.
        db.Put("discord:" + ApplicationId, this);
        return db.Get("discord:" + id, new AssetsConfig(id, [])).Normalized();
    }

    public bool CanImport => !ArtworkManaged && AlbumArtMappings.Length == 0;

    public AssetsConfig Remove(Mapping album) => this with
    {
        ArtworkManaged = true,
        AlbumArtMappings = AlbumArtMappings.Where(m => !album.SameAlbum(m)).ToArray()
    };

    public AssetsConfig Save(Mapping input)
    {
        var item = input.Normalized();
        if (item.AlbumArtist == "" || item.AlbumTitle == "" || item.AssetKey == "")
            throw new ArgumentException("Enter an album artist, title and Discord asset key.");
        return this with
        {
            ArtworkManaged = true,
            AlbumArtMappings = [.. AlbumArtMappings.Where(m => !item.SameAlbum(m)), item]
        };
    }

    // Wrap uses the last non-empty key for each normalized artist/title pair.
    public AssetsConfig Normalized() => this with
    {
        AlbumArtMappings = AlbumArtMappings.OfType<Mapping>().Select(m => m.Normalized())
            .Where(m => m.AlbumArtist != "" && m.AlbumTitle != "" && m.AssetKey != "")
            .GroupBy(m => m.Identity, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last()).ToArray()
    };

    public static AssetsConfig Read(string folder)
    {
        var file = Path.Combine(folder, "desktop-settings.json");
        if (folder != "" && File.Exists(file))
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            if (doc.RootElement.TryGetProperty("DiscordRpc", out var rpc) &&
               rpc.Deserialize<AssetsConfig>() is { ApplicationId: not null, AlbumArtMappings: not null } config)
                return config.Normalized();
        }
        return new("", []);
    }
}
internal interface IStatus : IDisposable
{
    void Set(RichPresence payload);
    void Clear();
}
internal sealed class DiscordStatus : IStatus
{
    readonly DiscordRpcClient client;
    public DiscordStatus(string id)
    {
        client = new DiscordRpcClient(id, -1, null, true, null);
        try
        {
            if (!client.Initialize())
                throw new InvalidOperationException("Discord not available.");
        }
        catch { client.Dispose(); throw; }
    }
    public void Set(RichPresence payload) => client.SetPresence(payload);
    public void Clear() => client.ClearPresence();
    public void Dispose() => client.Dispose();
}
internal sealed class Presence(Func<string, IStatus> connect) : IDisposable
{
    IStatus? status;
    AssetsConfig? lastPrefs;
    string last = "";
    DateTime expected, retry;
    static string Limit(string value)
    {
        if (value.Length < 2)
            value = "♫ " + value;
        return value.Length <= 120 ? value : value[..(char.IsHighSurrogate(value[118]) ? 118 : 119)] + "…";
    }
    public void Update(AssetsConfig prefs, bool enabled, Song? song, bool playing, double position)
    {
        if (!enabled || prefs.ApplicationId == "" || song == null)
        {
            Dispose();
            return;
        }
        var now = DateTime.UtcNow;
        if (retry > now)
            return;
        string key = prefs.ApplicationId + "|" + song.Id + "|" + playing;
        var start = now.AddSeconds(-Math.Max(0, position));
        if (ReferenceEquals(lastPrefs, prefs) && last == key && (!playing || Math.Abs((start - expected).TotalSeconds) < 2))
            return;
        try
        {
            status ??= connect(prefs.ApplicationId);
            status.Set(new RichPresence
            {
                Details = Limit(song.Title),
                State = Limit((playing ? "" : "Paused · ") + song.Artist),
                Assets = new Assets { LargeImageKey = prefs.Artwork(song), LargeImageText = Limit(song.Album) },
                Timestamps = playing ? new Timestamps(start) : new Timestamps()
            });
            last = key;
            lastPrefs = prefs;
            expected = start;
        }
        catch { Dispose(); retry = now.AddSeconds(30); }
    }
    public void Dispose()
    {
        try
        {
            status?.Clear();
        }
        catch { }
        try
        {
            status?.Dispose();
        }
        catch { }
        status = null;
        lastPrefs = null;
        last = "";
        retry = default;
    }
}
internal partial class Shell
{
    readonly Presence presence = new(id => new DiscordStatus(id));
    AssetsConfig assets = new("", []);
    bool sharing;
    void LoadAssets()
    {
        assets = db.Get("discord", new AssetsConfig("", [])).Normalized();
        if (assets.CanImport)
        {
            try
            {
                var imported = AssetsConfig.Read(archive);
                if (imported.ApplicationId != "" && (assets.ApplicationId == "" || assets.ApplicationId == imported.ApplicationId))
                {
                    assets = imported;
                    db.Put("discord", assets);
                }
            }
            catch (Exception e) { summary = "Could not load Discord artwork. " + e.Message; }
        }
    }
    bool Diagnostic => args.Any(x => x is "--capture" or "--check-player" or "--check-repeat" or "--check-close" or "--smoke") && Environment.GetEnvironmentVariable("OPACITY_PROFILE") != null;
    partial void Configure()
    {
        string path = Environment.GetEnvironmentVariable("WMPL_WRAP_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos", "media-player", "Legacy-WMP-Logger", "data");
        archive = db.Get("archive", Directory.Exists(Path.Combine(path, "snapshots")) ? path : "");
        summary = db.Get("lastImport", "");
        LoadAssets();
        sharing = !Diagnostic && db.Get("share", false);
    }
    partial void Share()
    {
        if (sharing)
            presence.Update(assets, true, active == null ? null : song, Playing, Position);
    }
}
