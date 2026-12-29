namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    ListenEntry[] Leaders(string kind) => songs
        .GroupBy(s => kind == "Artists" ? s.AlbumArtist : kind == "Albums" ? s.AlbumKey : s.Id)
        .Select(g => new ListenEntry(g.First(), g.Sum(s => s.Plays), null))
        .Where(e => e.Count > 0).OrderByDescending(e => e.Count).ThenBy(e => e.Track.Title).ToArray();

    void OpenRank(string kind, Song s)
    {
        if (kind == "Artists") Go("Artist", s.AlbumArtist);
        else if (kind == "Albums") Go("Album", s.AlbumKey);
        else StartTracks([s], 0);
    }

    Control HomePage()
    {
        var grid = GridOf("*,*,*", "Auto,Auto");
        grid.ColumnSpacing = 26;
        grid.RowSpacing = 19;
        var recent = Groups("Playlists").Select((group, i) => (group, time: mixes[i].Recent))
            .Concat(Groups("Albums").Select(group => (group, time: group.Songs.Max(s => s.Recent))))
            .Where(x => x.time > 0).OrderByDescending(x => x.time).Select(x => x.group).ToArray();
        offset = Math.Clamp(offset, 0, Math.Max(0, recent.Length - columns));
        var prev = ButtonOf(Glyph("M17 4 L9 12 L17 20", 15), () => { offset -= columns; ShowPage(); }, "icon", "Earlier albums");
        var next = ButtonOf(Glyph("M9 4 L17 12 L9 20", 15), () => { offset += columns; ShowPage(); }, "icon", "More albums");
        prev.IsEnabled = offset > 0;
        next.IsEnabled = offset + columns < recent.Length;
        var heading = GridOf("*,auto");
        heading.Put(Label("Recents", 23, true));
        heading.Put(Line(0, ButtonOf(Glyph("M4,3 H10 L13,6 H22 Q24,6 24,8 V21 Q24,23 22,23 H4 Q2,23 2,21 V5 Q2,3 4,3 Z M8,17 H18", 19),
            () => Go("Albums"), "icon", "Albums"), prev, next), 1);
        var strip = GridOf(string.Join(",", Enumerable.Repeat("*", columns)));
        int size = (int)((Math.Min(1420, Math.Max(788, Bounds.Width - 62)) - 56) / columns) - 18;
        int index = 0;
        foreach (var album in recent.Skip(offset).Take(columns)) strip.Put(Tile(album, size), index++);
        var box = grid.Put(Panel(Stack(9, heading, recent.Length > 0 ? strip :
            Label("Albums and playlists will appear here as you listen.", 14, false, "sub"))));
        box.Padding = new(28, 13, 28, 13);
        Grid.SetColumnSpan(box, 3);
        int column = 0;
        foreach (string kind in new[] { "Artists", "Albums", "Tracks" })
        {
            var stack = Stack(1, Label("Top " + kind, 23, true));
            stack.Children[0].Margin = new(0, 2, 0, 5);
            int i = 0;
            foreach (var entry in Leaders(kind).Take(5))
            {
                var line = GridOf("25,*,Auto");
                line.Put(Label($"{++i}.", 13, false, "sub"));
                line.Put(Label(entry.Label(kind), 13), 1).Margin = new(0, 0, 8, 0);
                line.Put(Label($"{entry.Count:N0} " + (entry.Count == 1 ? "listen" : "listens"), 13, false, "sub"), 2);
                var action = ButtonOf(line, () => OpenRank(kind, entry.Track));
                action.HorizontalAlignment = HorizontalAlignment.Stretch;
                action.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                action.Padding = new(0);
                action.MinHeight = 25;
                stack.Children.Add(action);
            }
            if (i == 0) stack.Children.Add(Label("No listens yet", 14, false, "sub"));
            stack.MinHeight = 197;
            var view = ButtonOf(Label("View All", 13).Style("link"), () => Go("Top", kind));
            view.Padding = new(0);
            view.Margin = new(0, 5, 0, 0);
            stack.Children.Add(view);
            grid.Put(Panel(stack, 22), column++, 1);
        }
        return new ScrollViewer { Content = grid };
    }

    Control TopPage()
    {
        string kind = page.Key;
        var entries = Leaders(kind);
        var list = Rows(entries, e =>
        {
            var row = GridOf("46,*,Auto");
            row.Put(Cover(e.Track.Cover, 34));
            row.Put(Label(e.Label(kind)), 1);
            row.Put(Label(e.Count == 1 ? "1 listen" : $"{e.Count:N0} listens", 13, false, "sub"), 2);
            return row;
        }, i => OpenRank(kind, entries[i].Track));
        return PageWith(Label("Top " + kind, 28, true), entries.Length == 0
            ? Center("No listens yet", "Finish a track to begin.") : Panel(list, 14));
    }

    Control HistoryPage()
    {
        var grid = GridOf();
        grid.Put(Label("Reading history…"));
        _ = LoadHistory(grid, generation);
        return PageWith(Line(18, Label("Listening history", 27, true),
            Label(songs.Sum(s => s.Plays) == 1 ? "1 lifetime listen" : $"{songs.Sum(s => s.Plays):N0} lifetime listens", 14, false, "sub")), grid);
    }

    async Task LoadHistory(Grid grid, int request)
    {
        var source = songs;
        try
        {
            var log = await Task.Run(() => db.ReadListening(source));
            if (closed || generation != request) return;
            var events = ListeningLog.Rank(log.Entries, "History", false);
            var list = Rows(events, entry =>
            {
                var row = GridOf("46,1.3*,*,Auto");
                row.Put(Cover(entry.Track.Cover, 34));
                row.Put(Label(entry.Track.Title), 1);
                row.Put(Label(entry.Track.Artist, 13, false, "sub"), 2);
                var when = entry.Since.HasValue ? $"{entry.Count} between {entry.Since:g} and {entry.At:g}" : $"{entry.At:g}";
                row.Put(Label(when, 13, false, "sub"), 3);
                return row;
            }, index => StartTracks([events[index].Track], 0));
            grid.Children.Clear();
            Control body = events.Length > 0 ? Panel(list, 15) :
                Center("No dated listens", "A listen counts when you play at least half a track and let it finish.");
            var unknown = log.Entries.Where(e => !e.At.HasValue).Sum(e => e.Count);
            grid.Put(unknown > 0 ? PageWith(Label($"{unknown:N0} earlier listens have no date.", 14, false, "sub"), body) : body);
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    Control SettingsPage()
    {
        var choose = Line(6);
        foreach (var value in new[] { "Light", "Dark", "System" })
            choose.Children.Add(ButtonOf(value, () => Run(() =>
            {
                db.Put("previewTheme", value);
                SetTheme(value);
                ShowPage();
            }), value == theme ? "major" : "outline"));
        static Grid Row(string name, Control control)
        {
            var grid = GridOf("*,Auto");
            grid.Put(Label(name)).Margin = new(0, 0, 10, 0);
            grid.Put(control, 1);
            return grid;
        }
        var input = new TextBox { PlaceholderText = "Local folder path", MinWidth = 360 };
        var paths = Stack(13, Row("Add music folder", Line(8, input, ButtonOf("Add", async () =>
        {
            if (!string.IsNullOrEmpty(input.Text) && Path.IsPathFullyQualified(input.Text) && Directory.Exists(input.Text))
                await Reload(input.Text);
            else Notify("Enter an existing absolute folder path.");
        }, "outline"), ButtonOf("Browse…", async () => await ChooseFolder(), "outline"))));
        foreach (string path in db.Get("previewFolders", Array.Empty<string>()))
            paths.Children.Add(Row(path, ButtonOf("Rescan", async () => await Reload(path), "outline")));
        return new ScrollViewer
        {
            Content = Stack(16, Label("Settings", 28, true), Label("Appearance", 19, true), Panel(Row("Theme", choose), 22),
                Label("Music folders", 19, true), Panel(paths, 22), Label("Listening preview", 19, true),
                Panel(Stack(8, Label($"{TrackCount(songs.Length)}   ·   {songs.Count(s => s.Missing):N0} offline   ·   {(OperatingSystem.IsWindows() ? "Windows Media" : "LibVLC")}"),
                    Label("Profile stored separately from the Windows library", 14, false, "sub"),
                    new SelectableTextBlock { Text = db.Root, TextWrapping = TextWrapping.Wrap }), 22))
        };
    }
}
