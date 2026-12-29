using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    static readonly string[] Tabs = ["Albums", "Tracks", "Artists", "Genres", "Playlists"];
    static string TrackCount(int count) => count == 1 ? "1 track" : $"{count:N0} tracks";
    sealed record Group(string Kind, string Key, string Name, string Subtitle, Song[] Songs, string? Cover);

    static ListBox Rows<T>(T[] items, Func<T, Control> make, Action<int>? start = null) where T : class
    {
        var list = new ListBox
        {
            ItemsSource = items, ItemTemplate = new FuncDataTemplate<T>((row, _) => make(row)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        if (start != null)
        {
            list.DoubleTapped += (_, e) =>
            {
                if (e.Source is not Control source || source.FindAncestorOfType<Button>() != null) return;
                if (source.FindAncestorOfType<ListBoxItem>(true) != null && list.SelectedIndex >= 0)
                    start(list.SelectedIndex);
            };
            list.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || list.SelectedIndex < 0) return;
                start(list.SelectedIndex);
                e.Handled = true;
            };
        }
        return list;
    }

    static Grid PageWith(Control header, Control body)
    {
        var grid = GridOf("*", "Auto,*");
        grid.RowSpacing = 19;
        grid.Put(header);
        grid.Put(body, 0, 1);
        return grid;
    }

    static Control Center(string title, string description, Control? action = null)
    {
        var message = Label(description, 14, false, "sub");
        message.TextWrapping = TextWrapping.Wrap;
        message.TextAlignment = TextAlignment.Center;
        var stack = Stack(12, Label(title, 22, true), message);
        if (action != null) stack.Children.Add(action);
        foreach (var item in stack.Children) item.HorizontalAlignment = HorizontalAlignment.Center;
        stack.MaxWidth = 490;
        stack.HorizontalAlignment = HorizontalAlignment.Center;
        stack.VerticalAlignment = VerticalAlignment.Center;
        return stack;
    }

    Control EmptyPage()
    {
        var setup = ButtonOf("Set up library", () => Go("Settings"), "major");
        setup.Margin = new(0, 10, 0, 0);
        setup.Padding = new(16, 8);
        return Panel(Stack(9, Label("Your music library", 25, true),
            Label("Choose a music folder to start listening. Your files stay where they are.", 14, false, "sub"),
            setup), 30);
    }

    Group[] Groups(string kind)
    {
        if (kind == "Playlists")
            return mixes.Select((mix, i) =>
            {
                var entries = mix.Keys.Select(key => byId.GetValueOrDefault(key)).OfType<Song>().ToArray();
                return new Group("Playlist", i.ToString(), mix.Name, TrackCount(entries.Length), entries,
                    string.IsNullOrEmpty(mix.Cover) ? entries.FirstOrDefault()?.Cover : mix.Cover);
            }).ToArray();
        var groups = songs.GroupBy(s => kind == "Artists" ? s.AlbumArtist : kind == "Genres" ? s.Genre : s.AlbumKey)
            .Select(g =>
            {
                var tracks = g.OrderBy(s => s.Album).ThenBy(s => s.Disc).ThenBy(s => s.Number).ThenBy(s => s.Title).ToArray();
                var first = tracks[0];
                return kind == "Albums"
                    ? new Group("Album", g.Key, first.Album, first.AlbumArtist, tracks, first.Cover)
                    : new Group(kind[..^1], g.Key, g.Key, TrackCount(tracks.Length), tracks, first.Cover);
            });
        return groups.OrderBy(g => g.Name).ToArray();
    }

    Control Tile(Group group, int size)
    {
        var image = Cover(group.Cover, size);
        var title = Label(group.Name);
        title.Margin = new(0, 4, 0, 0);
        var content = Stack(1, image, title, Label(group.Subtitle, 13, false, "sub"));
        content.Width = size;
        var button = ButtonOf(content, () => Go(group.Kind, group.Key), "", group.Name);
        button.Padding = new(5);
        button.HorizontalAlignment = HorizontalAlignment.Center;
        return button;
    }

    Control Tiles(Group[] items)
    {
        if (items.Length == 0) return Panel(Center("No playlists yet", "Use the playback menu to save the current queue as a playlist."));
        int size = (int)(Math.Min(1420, Math.Max(788, BodyWidth - 62)) / columns) - 17;
        return Rows(items.Chunk(columns).ToArray(), group =>
        {
            var strip = GridOf(string.Join(",", Enumerable.Repeat("*", columns)));
            for (int i = 0; i < group.Length; i++) strip.Put(Tile(group[i], size), i);
            strip.Margin = new(0, 0, 9, 8);
            return strip;
        }).Style("tiles");
    }

    Control LibraryPage()
    {
        var header = GridOf("Auto,*,Auto");
        var name = page.Name;
        if (!Tabs.Contains(name))
        {
            var group = Groups(name + "s").FirstOrDefault(g => g.Key == page.Key);
            if (group == null) return Center("Collection unavailable", "Return to your library to select another collection.");
            var details = GridOf("104,*,Auto");
            details.Put(Cover(group.Cover, 90));
            details.Put(Stack(3, Label(group.Name, 26, true), Label(group.Kind == "Album" ? $"{group.Subtitle}   ·   {TrackCount(group.Songs.Length)}" : group.Subtitle, 14, false, "sub")), 1).VerticalAlignment = VerticalAlignment.Center;
            details.Put(Line(8, ButtonOf("Play", () => PlayAll(group.Songs), "major"),
                ButtonOf("Shuffle", () => PlayAll(group.Songs, true), "outline"),
                ButtonOf("Add to queue", () => Run(() =>
                {
                    foreach (var s in group.Songs.Where(x => !x.Missing)) player.Add(s, false);
                    Notify("Added to Up next.");
                }), "outline")), 2);
            return PageWith(details, TrackTable(group.Songs));
        }
        tab = name;
        header.MinHeight = 42;
        var title = header.Put(Label("Library", 28, true));
        title.Margin = new(0, 0, 27, 0);
        var tabs = header.Put(Line(19), 1);
        foreach (var item in Tabs) tabs.Children.Add(ButtonOf(item, () => Go(item), name == item ? "tab current" : "tab"));
        if (name == "Tracks")
        {
            Button order = null!;
            order = ButtonOf(sort + "  ⌄", () => Menu(order,
                new[] { "Title", "Artist", "Album", "Length", "Most played" }
                    .Select(s => (s, (Action)(() => { sort = s; ShowPage(); }))).ToArray()));
            header.Put(order, 2);
            var tracks = sort switch
            {
                "Artist" => songs.OrderBy(s => s.Artist).ThenBy(s => s.Title),
                "Album" => songs.OrderBy(s => s.Album).ThenBy(s => s.Disc).ThenBy(s => s.Number),
                "Length" => songs.OrderByDescending(s => s.Seconds),
                "Most played" => songs.OrderByDescending(s => s.Plays),
                _ => songs.OrderBy(s => s.Title)
            };
            return PageWith(header, TrackTable(tracks.ToArray()));
        }
        var groups = Groups(name);
        if (name == "Albums")
        {
            Button order = null!;
            order = ButtonOf(albumSort + "  ⌄", () => Menu(order,
                new[] { "Title", "Artist", "Recently added", "Most played", "Duration" }
                    .Select(s => (s, (Action)(() => { albumSort = s; ShowPage(); }))).ToArray()));
            header.Put(order, 2);
            groups = albumSort switch
            {
                "Artist" => groups.OrderBy(g => g.Subtitle).ToArray(),
                "Recently added" => groups.OrderByDescending(g => g.Songs.Max(s => s.Added)).ToArray(),
                "Most played" => groups.OrderByDescending(g => g.Songs.Sum(s => s.Plays)).ToArray(),
                "Duration" => groups.OrderByDescending(g => g.Songs.Sum(s => s.Seconds)).ToArray(),
                _ => groups
            };
        }
        return PageWith(header, Tiles(groups));
    }

    void PlayAll(Song[] tracks, bool shuffle = false)
    {
        int start = Array.FindIndex(tracks, s => !s.Missing);
        if (start < 0) { Notify("No tracks are available. Reconnect your music folder."); return; }
        StartTracks(tracks, start, shuffle);
    }

    void StartTracks(Song[] tracks, int index, bool shuffle = false)
    {
        Run(() =>
        {
            player.Play(tracks, index, shuffle);
            playingMix = page.Name == "Playlist" && int.TryParse(page.Key, out var i) ? mixes.ElementAtOrDefault(i) : null;
            pendingMix = playingMix != null;
        });
    }

    readonly List<string> recentQueries = [];

    void RememberQuery()
    {
        if (page.Name != "Search" || string.IsNullOrWhiteSpace(page.Key)) return;
        string value = page.Key.Trim();
        recentQueries.RemoveAll(s => s.Equals(value, StringComparison.OrdinalIgnoreCase));
        recentQueries.Insert(0, value);
        if (recentQueries.Count > 10) recentQueries.RemoveAt(10);
    }

    void RecentSearches()
    {
        var rows = Stack(4);
        foreach (var query in recentQueries)
        {
            var pick = ButtonOf(Label(query), () => { Dismiss(); Go("Search", query); SearchBox.Focus(); SearchBox.SelectAll(); }, "", query);
            pick.HorizontalContentAlignment = HorizontalAlignment.Left;
            pick.HorizontalAlignment = HorizontalAlignment.Stretch;
            rows.Children.Add(pick);
        }
        if (rows.Children.Count == 0) rows.Children.Add(Explanation("Press Enter or open a result to remember a search for this session."));
        else rows.Children.Add(ButtonOf("Clear searches", () => { recentQueries.Clear(); Dismiss(); }, "outline"));
        Dialog("Recent searches", rows);
    }

    Control SearchPage()
    {
        var query = page.Key.Trim();
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        var matches = songs.Where(s => s.Search.Contains(query, comparison))
            .OrderByDescending(s => s.Title.Equals(query, comparison) || s.Original.Equals(query, comparison))
            .ThenByDescending(s => s.AlbumArtist.Equals(query, comparison))
            .ThenByDescending(s => s.AlbumArtist.StartsWith(query, comparison)).ThenBy(s => s.Title).ToArray();
        var albums = matches.Select(t => t.AlbumKey).ToHashSet();
        var groups = Groups("Albums").Where(g => albums.Contains(g.Key)).ToArray();
        if (page.Name == "Matches") return PageWith(Label("Albums", 24, true), Tiles(groups));
        var header = Stack(6);
        if (groups.Length > 0 && BodyHeight >= 650)
        {
            int n = Math.Min(columns, 6);
            var more = ButtonOf($"View all {groups.Length}", () => Go("Matches", page.Key));
            more.IsVisible = groups.Length > n;
            header.Children.Add(Pair(Label("Albums", 21, true), more));
            var strip = Line(9);
            foreach (var item in groups.Take(n)) strip.Children.Add(Tile(item, 128));
            header.Children.Add(strip);
        }
        header.Children.Add(Pair(Label("Songs", 21, true), Label(TrackCount(matches.Length), 14, false, "sub")));
        return PageWith(header, TrackTable(matches));
    }

    Control TrackTable(Song[] tracks)
    {
        if (tracks.Length == 0) return Panel(Center("No tracks found", "Try a different artist, album or song title."));
        const string widths = "46,1.2*,*,*,50,36";
        var table = GridOf("*", "40,*");
        var header = table.Put(GridOf(widths));
        header.Margin = new(12, 0, 22, 0);
        int col = 0;
        foreach (var heading in new[] { "Title", "Artist", "Album", "Length" })
            header.Put(Label(heading, 12, false, "sub"), ++col);
        table.Put(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom }.Style("rule"));
        void Play(int index) => StartTracks(tracks, index);
        var list = Rows(tracks, song =>
        {
            var row = GridOf(widths);
            row.Margin = new(0, 0, 7, 0);
            row.Put(Cover(song.Cover, 34)).HorizontalAlignment = HorizontalAlignment.Left;
            row.Put(Label(song.Title).Style("title"), 1).Margin = new(0, 0, 9, 0);
            row.Put(Label(song.Artist, 13, false, "sub"), 2).Margin = new(0, 0, 9, 0);
            row.Put(Label(song.Album, 13, false, "sub"), 3).Margin = new(0, 0, 9, 0);
            row.Put(Label(song.Missing ? "Offline" : Time(song.Seconds), 13, false, "sub"), 4);
            if (song.Missing) row.Opacity = .6;
            Button dots = null!;
            dots = ButtonOf(Icon(37, 17), () =>
            {
                var container = dots.FindAncestorOfType<ListBoxItem>();
                int index = container == null ? -1 : activeRows?.IndexFromContainer(container) ?? -1;
                Menu(dots, ("Play", () => Play(index)),
                    ("Play next", () => Run(() => player.Add(song, true))),
                    ("Add to queue", () => Run(() => player.Add(song, false))),
                    ("Save as playlist…", () => SaveList([song])),
                    ("View album", () => Go("Album", song.AlbumKey)));
            }, "icon", "Track options");
            dots.Opacity = .55;
            row.Put(dots, 5);
            return row;
        }, Play);
        activeRows = list;
        if (player.Current != null && tracks.Contains(player.Current)) list.SelectedItem = player.Current;
        table.Put(list, 0, 1);
        var panel = Panel(table);
        panel.Padding = new(17, 0, 14, 10);
        return panel;
    }

    async void SaveList(Song[] tracks)
    {
        if (tracks.Length == 0) return;
        var input = new TextBox { PlaceholderText = "Playlist name", MaxLength = 128 };
        var dialog = new Window
        {
            Title = "New playlist", Width = 410, Height = 194, CanResize = false, FontFamily = FontFamily,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background, Foreground = Foreground
        };
        var buttons = Line(8, ButtonOf("Cancel", () => dialog.Close()), ButtonOf("Save playlist", () => dialog.Close(input.Text)));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        dialog.Content = new Border { Padding = new(22), Child = Stack(13, Label($"Save {TrackCount(tracks.Length)}", 19, true), input, buttons) };
        dialog.Opened += (_, _) => input.Focus();
        var name = (await dialog.ShowDialog<string?>(this))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (mixes.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) { Notify("That playlist name is already in use."); return; }
        Run(() =>
        {
            var all = Mix.Read(db);
            var mix = new Mix { Name = name, Keys = tracks.Select(s => s.Id).ToList(), Edited = true };
            all.Add(mix);
            db.Put("mixes", all);
            mixes.Add(mix);
            Go("Playlists");
        });
    }
}
