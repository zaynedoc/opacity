using DiscordRPC;
namespace Opal;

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
    Song? lastSong;
    bool wasPlaying;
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
        var start = now.AddSeconds(-Math.Max(0, position));
        if (ReferenceEquals(lastPrefs, prefs) && ReferenceEquals(lastSong, song) && wasPlaying == playing &&
            (!playing || Math.Abs((start - expected).TotalSeconds) < 2))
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
            lastSong = song;
            wasPlaying = playing;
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
        lastSong = null;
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
