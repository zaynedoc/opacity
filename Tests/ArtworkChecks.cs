using Opal;

internal static class ArtworkChecks
{
    public static void Run(Library db, Action<bool, string> check)
    {
        const string first = "abcdefab-1234-5678-abcd-000000000001";
        const string second = "12345678-1234-5678-abcd-000000000002";
        static Song Album(string release, string artist = "Various Artists", string title = "Soundtrack") =>
            new() { Id = "track", Album = title, AlbumArtist = artist, Artist = "Guest", Release = release };

        var disc = Album(first.ToUpperInvariant());
        var other = Album(second);
        var alias = new Mapping("Various Artists", "Soundtrack", "shared");
        var legacy = new AssetsConfig("111", [alias]);
        var album = Mapping.For(disc);
        var pinned = legacy.Save(album with { AssetKey = " Special " });
        check(pinned.Artwork(disc) == "special" && pinned.Artwork(other) == "shared" &&
            pinned.Artwork(Album("")) == "shared" && pinned.AlbumArtMappings.Single() == alias,
            "release takes priority without altering the older name rule or other editions");
        var translated = Album(first, "別名", "New title");
        translated.Disc = 2;
        translated.Artist = "Guest 2";
        translated.Title = "Display title";
        check(pinned.Artwork(translated) == "special" && pinned.Artwork(Album(second, "別名", "New title")) == "wmp_empty",
            "release survives translation, alternate performer and second disc without title-only matches");
        var bonus = Album("");
        Song.GroupExtensions([disc, bonus]);
        check(pinned.Artwork(bonus) == "special" && bonus.Release == "", "grouped bonus track uses parent artwork without retagging");
        var exact = pinned.Save(Mapping.For(other) with { AssetKey = "standard" });
        var rows = exact.Rows([album, Mapping.For(other), Mapping.For(translated)]);
        check(rows.Length == 3 && rows.Select(r => r.AssetKey).ToHashSet().SetEquals(["special", "standard", "shared"]),
            "same-name editions stay separate, shared rule remains editable");
        var inherited = pinned.Rows([Mapping.For(translated), Mapping.For(other)]);
        check(inherited.Length == 2 && inherited.Any(r => r.AlbumArtist == "別名" && r.AssetKey == "special") &&
            inherited.Any(r => r.ReleaseId == second && r.AssetKey == "shared"), "manager shows current labels and effective artwork");
        var muted = pinned.Save(album with { AssetKey = AssetsConfig.DefaultKey });
        db.Put("discord", muted);
        var restored = new Library(db.Root).Get("discord", legacy).Normalized();
        check(restored.Artwork(disc) == "wmp_empty" && restored.Artwork(other) == "shared" &&
            restored.Remove(album).Artwork(disc) == "shared", "default choice and reset survive serialization");
        var switched = restored.ForApplication(db, "222").Save(album with { AssetKey = "second-app" });
        check(switched.Artwork(disc) == "second-app" && switched.ForApplication(db, "111").Artwork(disc) == "wmp_empty",
            "release choices remain local to a Discord application");
        var preserved = legacy.AfterEdit([disc], [translated]);
        check(preserved.Artwork(translated) == "shared" && preserved.Artwork(disc) == "shared" &&
            legacy.Artwork(translated) == "wmp_empty", "successful same-release rename retains the legacy match and alias");
        var conflict = legacy.Save(new Mapping("別名", "New title", "different"));
        check(legacy.AfterEdit([disc], [Album(second, "Other")]) == legacy &&
            legacy.AfterEdit([disc], [Album("", "Other")]) == legacy &&
            conflict.AfterEdit([disc, translated], [Album(first, "Other")]) == conflict &&
            conflict.AfterEdit([disc], [translated]) == conflict && pinned.AfterEdit([disc], [translated]) == pinned,
            "release changes and conflicting rules cannot silently rebind artwork");
        var broken = (legacy with { ReleaseMappings = [alias with { ReleaseId = "bad", AssetKey = "bad" }] }).Normalized();
        check(broken.ReleaseMappings.Length == 0 && broken.Artwork(Album("bad")) == "shared" &&
            Mapping.For(Album(Guid.Empty.ToString())).ReleaseId == "", "malformed release IDs never become global overrides");
        var fake = new TestStatus();
        using var presence = new Presence(_ => fake);
        presence.Update(exact, true, disc, false, 0);
        presence.Update(exact, true, other, false, 0);
        check(fake.Data?.Assets.LargeImageKey == "standard", "reloaded paused track reflects changed release without restarting playback");
    }
}
