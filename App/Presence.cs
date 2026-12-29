using DiscordRPC;
namespace Opal;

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
