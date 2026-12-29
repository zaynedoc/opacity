namespace Opal;

internal sealed partial record AssetsConfig
{
    public AssetsConfig ForApplication(Library db, string id)
    {
        if (ApplicationId == id || ApplicationId == "") return this with { ApplicationId = id };
        // Keys belong to a specific Discord application. Preserve them when switching IDs.
        db.Put("discord:" + ApplicationId, this);
        return db.Get("discord:" + id, new AssetsConfig(id, [])).Normalized();
    }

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
