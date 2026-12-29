namespace Opal;

internal sealed record Mapping(string AlbumArtist, string AlbumTitle, string AssetKey, string ReleaseId = "")
{
    static string Clean(string text) => string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // A grouped bonus track shares its parent album's artwork, without retagging the track.
    public static Mapping For(Song song) => new Mapping(
        string.IsNullOrWhiteSpace(song.AlbumArtist) ? song.Artist : song.AlbumArtist,
        song.Album, "", song.GroupRelease != "" ? song.GroupRelease : song.Release).Normalized();

    public Mapping Normalized() => new(Clean(AlbumArtist), Clean(AlbumTitle), AssetKey?.Trim().ToLowerInvariant() ?? "",
        Guid.TryParse(ReleaseId, out var id) && id != Guid.Empty ? id.ToString("D") : "");

    internal string NameIdentity => "name:" + AlbumArtist + "\u001f" + AlbumTitle;
    internal string Identity => ReleaseId != "" ? "release:" + ReleaseId : NameIdentity;
    public bool SameName(Mapping other) =>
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
internal sealed partial record AssetsConfig(string ApplicationId, Mapping[] AlbumArtMappings, bool ArtworkManaged = false)
{
    public const string DefaultKey = "wmp_empty";

    // Keep edition-specific choices out of the legacy artist/title namespace.
    public Mapping[] ReleaseMappings { get; init; } = [];
    internal IEnumerable<Mapping> AllMappings => AlbumArtMappings.Concat(ReleaseMappings);
    public bool CanImport => !ArtworkManaged && AlbumArtMappings.Length == 0 && ReleaseMappings.Length == 0;

    public Mapping? Find(Mapping album)
    {
        if (album.ReleaseId != "" && ReleaseMappings.LastOrDefault(m => m.ReleaseId == album.ReleaseId) is { } exact)
            return exact;
        return AlbumArtMappings.LastOrDefault(album.SameName);
    }
    public string Artwork(Song song) => Find(Mapping.For(song))?.AssetKey ?? DefaultKey;

    // Show current names for renamed releases. A shared name rule is editable from
    // the release that inherits it, and remains available when no releases use it.
    public Mapping[] Rows(IEnumerable<Mapping> library)
    {
        var rows = new List<Mapping>();
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var album in library.DistinctBy(m => m.Identity, StringComparer.OrdinalIgnoreCase))
        {
            var saved = Find(album);
            rows.Add(album with { AssetKey = saved?.AssetKey ?? "" });
            if (saved != null) shown.Add(saved.Identity);
        }
        return rows.Concat(AllMappings.Where(m => !shown.Contains(m.Identity)))
            .OrderByDescending(m => m.AssetKey != "").ThenBy(m => m.AlbumArtist).ThenBy(m => m.AlbumTitle).ToArray();
    }

    public AssetsConfig Remove(Mapping album) => album.ReleaseId == ""
        ? this with { ArtworkManaged = true, AlbumArtMappings = AlbumArtMappings.Where(m => !m.SameName(album)).ToArray() }
        : this with { ArtworkManaged = true, ReleaseMappings = ReleaseMappings.Where(m => m.ReleaseId != album.ReleaseId).ToArray() };

    public AssetsConfig Save(Mapping input)
    {
        var item = input.Normalized();
        if (item.AlbumArtist == "" || item.AlbumTitle == "" || item.AssetKey == "")
            throw new ArgumentException("Enter an album artist, title and Discord asset key.");
        if (!string.IsNullOrEmpty(input.ReleaseId) && item.ReleaseId == "")
            throw new ArgumentException("Invalid release ID.");
        var cleared = Remove(item);
        return item.ReleaseId == ""
            ? cleared with { AlbumArtMappings = [.. cleared.AlbumArtMappings, item] }
            : cleared with { ReleaseMappings = [.. cleared.ReleaseMappings, item] };
    }

    // Preserve an established name match when a successful edit renames the same release.
    // Never carry an old choice to another release or choose between conflicting keys.
    public AssetsConfig AfterEdit(IEnumerable<Song> before, IEnumerable<Song> after)
    {
        var albums = before.Select(Mapping.For).Distinct().ToArray();
        if (albums.Length == 0 || albums[0].ReleaseId == "" || albums.Any(m => m.ReleaseId != albums[0].ReleaseId) ||
            ReleaseMappings.Any(m => m.ReleaseId == albums[0].ReleaseId)) return this;
        var keys = albums.Select(m => Find(m)?.AssetKey).Distinct().ToArray();
        if (keys.Length != 1 || keys[0] is not string key) return this;
        var current = after.Select(Mapping.For).Distinct().ToArray();
        if (current.Length != 1 || current[0].ReleaseId != albums[0].ReleaseId ||
            current[0].SameName(albums[0]) || Find(current[0]) != null) return this;
        if (current[0].AlbumArtist == "" || current[0].AlbumTitle == "") return this;
        return Save(current[0] with { AssetKey = key });
    }

    // Wrap uses the last non-empty key for each normalized artist/title pair.
    public AssetsConfig Normalized()
    {
        static Mapping[] Clean(Mapping[]? items, bool byRelease) => (items ?? []).OfType<Mapping>()
            .Select(m => m.Normalized())
            .Where(m => (m.ReleaseId != "") == byRelease && m.AlbumArtist != "" && m.AlbumTitle != "" && m.AssetKey != "")
            .GroupBy(m => m.Identity, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last()).ToArray();
        return this with { AlbumArtMappings = Clean(AlbumArtMappings, false), ReleaseMappings = Clean(ReleaseMappings, true) };
    }
}
