namespace Opal;

internal partial class Shell
{
    void DiscordArtwork(string filter = "")
    {
        // Keep saved mappings editable even when their albums are outside the library.
        var library = songs.Select(s => (album: Mapping.For(s), song: s))
            .DistinctBy(x => x.album.Identity, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.album.Identity, x => x.song, StringComparer.OrdinalIgnoreCase);
        var albums = assets.Rows(library.Values.Select(Mapping.For));
        var duplicates = albums.GroupBy(m => m.NameIdentity, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var searchBox = Field(filter);
        var panel = new Grid { Height = Math.Clamp(frame.ActualHeight - 310, 150, 390) };
        void Back() => DiscordArtwork(searchBox.Text);
        void ShowAlbums()
        {
            string query = searchBox.Text.Trim();
            var rows = albums.Where(m => $"{m.AlbumArtist} {m.AlbumTitle} {m.AssetKey} {m.ReleaseId}".Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            panel.Children.Clear();
            if (rows.Length == 0)
            {
                Place(panel, Center(T("No albums found", 18, 400, Muted)));
                return;
            }
            Place(panel, new SongList(rows.Length, i =>
            {
                var mapping = rows[i];
                var track = library.GetValueOrDefault(mapping.Identity);
                var row = Cols("66", "1.4*", "*", "108");
                Place(row, Art(track?.Cover ?? "", 50));
                string scope = mapping.ReleaseId == "" ? "Artist and title" : $"Release {mapping.ReleaseId[..8]}";
                string label = duplicates.Contains(mapping.NameIdentity) ? scope + " · " + mapping.AlbumArtist : mapping.AlbumArtist;
                var names = V(T(mapping.AlbumTitle, 18, 600), Space(4), T(label, 16, 400, Muted));
                names.VerticalAlignment = VerticalAlignment.Center;
                names.ToolTip = mapping.AlbumTitle + "\n" + mapping.AlbumArtist + "\n" + (mapping.ReleaseId == "" ? scope : mapping.ReleaseId);
                Place(row, Pad(names, 0, 0, 16, 0), 0, 1);
                bool saved = mapping.AssetKey != "";
                var key = T(mapping.AssetKey == AssetsConfig.DefaultKey ? "Default image" : saved ? mapping.AssetKey : "—", 16, 400, Muted);
                key.ToolTip = mapping.AssetKey;
                Place(row, Pad(key, 0, 0, 14, 0), 0, 2);
                Place(row, Right(ActionButton(saved ? "Edit" : "Map", () => EditDiscordArtwork(mapping, track, Back))), 0, 3);
                return Pad(row, 0, 9, 12, 9);
            }));
        }
        searchBox.TextChanged += (_, _) => ShowAlbums();
        ShowAlbums();
        var actions = H();
        if (active != null && song is { } current)
        {
            actions.Children.Add(Link("Use current track", () => EditDiscordArtwork(Mapping.For(current), current, Back)));
            actions.Children.Add(Gap(22));
        }
        actions.Children.Add(ActionButton("New mapping", () => EditDiscordArtwork(null, null, Back), true));
        Dialog("Discord artwork", V(Input(searchBox, "Search by artist, album, release ID or asset key", true), Space(12), panel,
            Space(14), Rule(), Space(18), Pair(T($"{albums.Count(m => m.AssetKey != ""):N0} mapped", 17, 400, Muted), actions)), 820, searchBox);
    }

    void EditDiscordArtwork(Mapping? album, Song? track, Action? back = null)
    {
        var saved = album == null ? null : assets.Find(album);
        var artist = Field(album?.AlbumArtist ?? "");
        var title = Field(album?.AlbumTitle ?? "");
        var key = Field(saved?.AssetKey ?? "");
        var feedback = T("", 16, 400, WarningInk);
        void Finish()
        {
            Dismiss();
            back?.Invoke();
        }
        void Apply(AssetsConfig next)
        {
            db.Put("discord", next);
            assets = next;
            Share();
            Finish();
        }
        void Save()
        {
            var input = new Mapping(artist.Text, title.Text, Mapping.KeyFromInput(key.Text), album?.ReleaseId ?? "").Normalized();
            if (input.AssetKey == "")
            {
                feedback.Text = "Enter an asset key or image filename without the folder path.";
                return;
            }
            if (input.AlbumArtist == "" || input.AlbumTitle == "")
            {
                feedback.Text = "Enter an album artist and title.";
                return;
            }
            if (saved == null && assets.Find(input) != null)
            {
                feedback.Text = "This album is already mapped. Edit its existing key instead.";
                return;
            }
            Apply(assets.Save(input));
        }
        void OpenPortal()
        {
            string app = ulong.TryParse(assets.ApplicationId, out var id) ? id.ToString(CultureInfo.InvariantCulture) : "select";
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    $"https://discord.com/developers/applications/{app}/rich-presence/assets") { UseShellExecute = true });
            }
            catch (Exception) { feedback.Text = "Could not open the Discord Developer Portal."; }
        }
        var content = V();
        bool manual = album == null || album.AlbumArtist == "" || album.AlbumTitle == "";
        if (manual)
            content.Children.Add(Across(Labeled("Album artist", artist), Labeled("Album title", title)));
        else
        {
            var info = Cols("104", "*");
            Place(info, Art(track?.Cover ?? "", 86));
            var labels = V(T(title.Text, 22, 600), Space(6), T(artist.Text, 18, 400, Muted));
            labels.VerticalAlignment = VerticalAlignment.Center;
            labels.ToolTip = title.Text + "\n" + artist.Text;
            Place(info, labels, 0, 1);
            content.Children.Add(info);
            content.Children.Add(Space(12));
            content.Children.Add(T(album!.ReleaseId == "" ? "Applies by album artist and title." :
                $"MusicBrainz release · {album.ReleaseId}", 15, 400, Muted));
        }
        key.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        var buttons = H(ActionButton("Cancel", Finish), Gap(12), ActionButton("Save", Save, true));
        var links = H(Link("Use default", () => key.Text = AssetsConfig.DefaultKey), Gap(20),
            Link("Open Art Assets", OpenPortal));
        UIElement footer = Right(buttons);
        if (saved != null)
        {
            // A release can inherit a shared rule. Removing it here would affect other editions.
            var action = album!.ReleaseId != "" && saved.ReleaseId == ""
                ? Link("Edit name mapping", () => EditDiscordArtwork(saved, null, () => EditDiscordArtwork(album, track, back)))
                : Link(saved.ReleaseId == "" ? "Remove mapping" : "Reset to automatic", () => Apply(assets.Remove(saved)));
            footer = Pair(LeftAligned(action), footer);
        }
        content.Children.Add(V(Space(22), Pair(T("Discord asset key", 16, 500, Muted), links),
            Space(6), Input(key, "Asset key or uploaded image filename"), Pad(feedback, 0, 7, 0, 15), footer));
        Dialog("Discord artwork", content, 640, manual ? artist : key);
    }
}
