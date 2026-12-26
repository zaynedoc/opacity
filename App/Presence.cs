using DiscordRPC;
namespace Opal;

internal sealed record Mapping(string AlbumArtist, string AlbumTitle, string AssetKey);
internal sealed record AssetsConfig(string ApplicationId, Mapping[] AlbumArtMappings)
{
    public static AssetsConfig Read(string folder)
    {
        var file = Path.Combine(folder, "desktop-settings.json");
        if (folder != "" && File.Exists(file))
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            if (doc.RootElement.TryGetProperty("DiscordRpc", out var rpc) &&
               rpc.Deserialize<AssetsConfig>() is { ApplicationId: not null, AlbumArtMappings: not null } config)
                return config;
        }
        return new("", []);
    }
    public string Artwork(Song s)
    {
        bool Match(string? a, string b) => string.Equals(a?.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        var options = AlbumArtMappings.Where(m => Match(m.AlbumTitle, s.Album)).ToArray();
        var key = (options.FirstOrDefault(m => Match(m.AlbumArtist, s.AlbumArtist) || Match(m.AlbumArtist, s.Artist)) ??
            (options.Length == 1 ? options[0] : null))?.AssetKey;
        return string.IsNullOrWhiteSpace(key) ? "wmp_empty" : key;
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
        if (last == key && (!playing || Math.Abs((start - expected).TotalSeconds) < 2))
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
        last = "";
        retry = default;
    }
}
internal partial class Shell
{
    readonly Presence presence = new(id => new DiscordStatus(id));
    AssetsConfig assets = new("", []);
    bool sharing, background, quitting;
    System.Windows.Forms.NotifyIcon? tray;
    void LoadAssets()
    {
        assets = db.Get("discord", new AssetsConfig("", []));
        if (assets.AlbumArtMappings.Length == 0)
        {
            try
            {
                var imported = AssetsConfig.Read(archive);
                if (imported.ApplicationId != "")
                {
                    assets = assets.ApplicationId == "" ? imported : imported with
                    {
                        ApplicationId = assets.ApplicationId
                    };
                    db.Put("discord", assets);
                }
            }
            catch (Exception e) { summary = "Could not load Discord artwork. " + e.Message; }
        }
    }
    bool Diagnostic => args.Any(x => x is "--capture" or "--check-player" or "--check-repeat" or "--smoke") && Environment.GetEnvironmentVariable("OPACITY_PROFILE") != null;
    partial void Configure()
    {
        string path = Environment.GetEnvironmentVariable("WMPL_WRAP_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos", "media-player", "Legacy-WMP-Logger", "data");
        archive = db.Get("archive", Directory.Exists(Path.Combine(path, "snapshots")) ? path : "");
        summary = db.Get("lastImport", "");
        LoadAssets();
        sharing = !Diagnostic && db.Get("share", false);
        background = !Diagnostic && db.Get("tray", false);
        Closing += (_, e) =>
        {
            if (quitting || Diagnostic)
                return;
            if (importing && !background)
            {
                Info(ripping != null ? "Finish or stop the CD rip before closing." : "Wait for the library refresh to finish before closing.");
                e.Cancel = true;
                return;
            }
            if (!background)
                return;
            e.Cancel = true;
            if (tray == null)
            {
                var menu = new System.Windows.Forms.ContextMenuStrip
                {
                    ShowImageMargin = false,
                    ShowCheckMargin = false
                };
                StyleTray(menu);
                menu.Items.Add("Open Opacity", null, (_, _) => RestorePlayer());
                menu.Items.Add("Play / pause", null, (_, _) => Toggle());
                menu.Items.Add("Quit", null, (_, _) => { if (importing) { RestorePlayer(); Info(ripping != null ? "Finish or stop the CD rip before quitting." : "The library is still refreshing."); return; } quitting = true; Close(); });
                tray = new()
                {
                    Text = Title,
                    Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
                    ContextMenuStrip = menu
                };
                tray.DoubleClick += (_, _) => RestorePlayer();
            }
            tray.Visible = true;
            Hide();
        };
        Closed += (_, _) => { presence.Dispose(); tray?.Dispose(); };
    }
    static System.Drawing.Color TrayColor(string key)
    {
        var c = BrushOf(key).Color;
        return System.Drawing.Color.FromArgb(c.R, c.G, c.B);
    }
    static void StyleTray(System.Windows.Forms.ContextMenuStrip menu)
    {
        menu.BackColor = TrayColor(MenuBg);
        menu.ForeColor = TrayColor(Ink);
        menu.Renderer = new System.Windows.Forms.ToolStripProfessionalRenderer(new TrayColors()) { RoundedEdges = false };
    }
    sealed class TrayColors : System.Windows.Forms.ProfessionalColorTable
    {
        public override System.Drawing.Color ToolStripDropDownBackground => TrayColor(MenuBg);
        public override System.Drawing.Color MenuItemSelected => TrayColor(MenuHighlight);
        public override System.Drawing.Color MenuItemBorder => MenuItemSelected;
        public override System.Drawing.Color MenuBorder => TrayColor(Ui.MenuBorder);
    }
    void RestorePlayer()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        if (tray != null)
            tray.Visible = false;
    }
    partial void Share()
    {
        if (sharing)
            presence.Update(assets, true, active == null ? null : song, Playing, Position);
    }
}
