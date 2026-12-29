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
            // During recycling Avalonia can clear Content before detaching the old template.
            ItemsSource = items, ItemTemplate = new FuncDataTemplate<T>((row, _) => row is null ? null : make(row)),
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
                if (e.Key != Key.Enter || list.SelectedIndex < 0 || e.Source is Button or CheckBox) return;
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
            return mixes.Select(mix =>
            {
                var entries = Entries(mix);
                return new Group("Playlists", mix.Name, mix.Name, TrackCount(entries.Length), entries,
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
        button.Tag = new Site(group.Name, () => Go(group.Kind, group.Key),
            () => new(group.Songs, group.Kind == "Playlists" ? mixes.Where(m => m.Name == group.Key).ToArray() : []),
            Target: group.Kind == "Playlists" ? mixes.FirstOrDefault(m => m.Name == group.Key) : null);
        button.Padding = new(5);
        button.HorizontalAlignment = HorizontalAlignment.Center;
        return button;
    }

    Control Tiles(Group[] items, int inset = 0)
    {
        if (items.Length == 0) return Panel(Center("No playlists yet", "Use the playback menu to save the current queue as a playlist."));
        int width = (int)Math.Min(1420, Math.Max(788, BodyWidth - 62)) - inset;
        int columns = Math.Clamp(width / 146, 3, 9);
        int size = width / columns - 17;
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
        var name = page.Name switch { "Artist" => "Artists", "Genre" => "Genres", _ => page.Name };
        if (!Tabs.Contains(name))
        {
            var group = Groups(name + "s").FirstOrDefault(g => g.Key == page.Key);
            if (group == null) return Center("Collection unavailable", "Return to your library to select another collection.");
            return AlbumDetail(group);
        }
        tab = name;
        header.MinHeight = 42;
        var title = header.Put(Label("Library", 28, true));
        title.Margin = new(0, 0, 27, 0);
        var tabs = header.Put(Line(19), 1);
        foreach (var item in Tabs)
        {
            var button = ButtonOf(item, () => Go(item), name == item ? "tab current" : "tab");
            button.Tag = new Site(item, () => Go(item), Picker: item == "Playlists");
            tabs.Children.Add(button);
        }
        if (name == "Playlists")
            header.Put(ButtonOf("New playlist", () => SaveList([]), "major"), 2).Tag = new Site("New playlist", Create: true);
        if (name is "Artists" or "Genres" or "Playlists") return PageWith(header, SplitLibrary(name));
        if (name == "Tracks")
        {
            Button order = null!;
            order = ButtonOf(sort + "  ⌄", () => Menu(order,
                new[] { "Title", "Artist", "Album", "Length", "Recently added", "Most played" }
                    .Select(s => (s, (Action)(() => { sort = s; ShowPage(); }))).ToArray()));
            header.Put(order, 2);
            var tracks = sort switch
            {
                "Artist" => songs.OrderBy(s => s.Artist).ThenBy(s => s.Title),
                "Album" => songs.OrderBy(s => s.Album).ThenBy(s => s.Disc).ThenBy(s => s.Number),
                "Recently added" => songs.OrderByDescending(s => s.Added),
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
        if (start < 0) { MissingDialog(tracks); return; }
        if (tracks.Any(s => s.Missing)) Notify($"Skipping {tracks.Count(s => s.Missing):N0} unavailable tracks.");
        StartTracks(tracks, start, shuffle);
    }

    void StartTracks(Song[] tracks, int index, bool shuffle = false)
    {
        if ((uint)index >= tracks.Length) return;
        if (tracks[index].Missing) { MissingDialog([tracks[index]]); return; }
        RememberQuery();
        Run(() =>
        {
            player.Play(tracks, index, shuffle);
            playingMix = activeMix;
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

    Button MissingBadge(Song[] tracks)
    {
        int count = tracks.Count(s => s.Missing);
        var badge = ButtonOf($"{count:N0} offline", () => MissingDialog(tracks), "", "Review unavailable files");
        badge.IsVisible = count > 0;
        return badge;
    }

    Control AlbumDetail(Group group)
    {
        var tracks = group.Songs.OrderBy(t => t.GroupRelease != "").ThenBy(t => t.Disc)
            .ThenBy(t => t.Number).ThenBy(t => t.Title).ToArray();
        _ = CheckCollection(tracks);
        var head = Pair(Label("Album", 28, true), MissingBadge(tracks));
        int size = (int)Math.Clamp(BodyHeight - 426, 124, 320);
        var grid = GridOf("296,*");
        grid.ColumnSpacing = 24;
        var cover = Cover(group.Cover, Math.Min(290, size));
        cover.HorizontalAlignment = HorizontalAlignment.Left;
        var title = Label(group.Name, 24, true);
        ToolTip.SetTip(title, group.Name);
        title.Tag = cover.Tag = new Site("", Take: () => new(tracks, []));
        var artist = ButtonOf(Label(group.Subtitle, 17), () => Go("Artist", group.Songs[0].AlbumArtist), "", group.Subtitle);
        artist.Padding = new(0);
        var actions = Line(4, ButtonOf("Play album", () => PlayAll(tracks), "major"),
            ButtonOf("Shuffle", () => PlayAll(tracks, true), "outline"),
            ButtonOf("Add to playlist", () => ChooseTargets(new(tracks, [])), "outline"));
        foreach (var button in actions.Children.OfType<Button>()) button.Padding = new(7, 5);
        var details = Stack(9, cover, title, artist,
            Label($"{tracks[0].Genre}   ·   {TrackCount(tracks.Length)}   ·   {Time(tracks.Sum(t => t.Seconds))}", 13, false, "sub"),
            actions, ButtonOf("Add to queue", () => Run(() =>
            {
                foreach (var track in tracks.Where(t => !t.Missing)) player.Add(track, false);
                Notify("Available tracks added to Up next.");
            })));
        grid.Put(new ScrollViewer { Content = details });
        grid.Put(TrackTable(tracks, album: true), 1);
        return PageWith(head, grid);
    }

    Control SplitLibrary(string name)
    {
        var groups = Groups(name);
        if (groups.Length == 0) return Center("No playlists yet", "Choose New playlist to start a collection.");
        bool playlists = name == "Playlists";
        var current = groups.FirstOrDefault(g => g.Key == page.Key) ?? groups[0];
        var grid = GridOf("210,*");
        grid.ColumnSpacing = 24;
        var batch = new Choices(groups.Length, "playlists", rows =>
            new(rows.SelectMany(i => groups[i].Songs).ToArray(), rows.Select(i => mixes[i]).ToArray()));
        var sidebar = Rows(groups.Select((group, i) => new GroupRow(group, i)).ToArray(), row =>
        {
            var g = row.Group;
            int count = playlists ? g.Songs.Length : g.Songs.DistinctBy(t => t.AlbumKey).Count();
            var content = Pair(Label(g.Name, 14), Label(count.ToString("N0"), 13, false, "sub"));
            var button = ButtonOf(content, () => Go(name, g.Key), "", g.Name);
            button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new(0);
            var mix = playlists ? mixes[row.Index] : null;
            button.Tag = new Site(g.Name, () => Go(name, g.Key),
                () => playlists ? SelectedBatch(batch, row.Index) : new(g.Songs, []),
                Target: mix, Group: playlists ? batch : null, Index: row.Index);
            return button;
        });
        if (playlists) sidebar.ContainerPrepared += (_, e) => MarkRow((ListBoxItem)e.Container, batch, e.Index);
        sidebar.SelectedIndex = Array.IndexOf(groups, current);
        sidebar.Loaded += (_, _) => sidebar.ScrollIntoView(sidebar.SelectedIndex);
        grid.Put(Panel(sidebar, 8));
        if (playlists) grid.Put(PlaylistDetail(mixes[sidebar.SelectedIndex]), 1);
        else
        {
            var keys = current.Songs.Select(s => s.AlbumKey).ToHashSet();
            var albums = Groups("Albums").Where(g => keys.Contains(g.Key)).ToArray();
            var title = Label(current.Name, 25, true);
            title.Tag = new Site("", Take: () => new(current.Songs, []));
            grid.Put(PageWith(Pair(title, Label($"{albums.Length:N0} albums", 14, false, "sub")), Tiles(albums, 234)), 1);
        }
        return grid;
    }

    sealed record GroupRow(Group Group, int Index);

    Control TrackTable(Song[] tracks, Mix? mix = null, bool album = false)
    {
        if (tracks.Length == 0) return Panel(Center("No tracks found", "Try a different artist, album or song title."));
        bool headerVisible = mix == null && page.Name != "Search";
        var widths = (mix == null ? "0," : "24,") + (album ? "40,1.2*,*,0,56,36" : "46,1.2*,*,*,56,36");
        var table = GridOf("*", headerVisible ? "40,*" : "0,*");
        if (headerVisible)
        {
            var header = table.Put(GridOf(widths));
            header.Margin = new(12, 0, 22, 0);
            int col = 0;
            foreach (var heading in album ? new[] { "#", "Display title", "Title", "", "Length" } :
                ["", "Title", "Artist", "Album", "Length"])
                header.Put(Label(heading, 12, false, "sub"), ++col);
            table.Put(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom }.Style("rule"));
        }
        void Play(int index) => StartTracks(tracks, index);
        var choices = new Choices(tracks.Length, "tracks", rows =>
            new(rows.Select(i => tracks[i]).ToArray(), mix == null ? [] : [mix]));
        trackChoices = choices;
        var list = Rows(tracks.Select((s, i) => new Slot(s, i)).ToArray(), slot =>
        {
            var song = slot.Track;
            int index = slot.Index;
            var row = GridOf(widths);
            row.Margin = new(0, 0, 7, 0);
            if (mix != null) row.Put(Label("⠿", 15, false, "sub"));
            row.Put(album ? (Control)Label(song.Number > 0 ? song.Number.ToString() : (index + 1).ToString(), 13, false, "sub") :
                Cover(song.Cover, 34), 1).HorizontalAlignment = HorizontalAlignment.Left;
            row.Put(Label(song.Title).Style("title"), 2).Margin = new(0, 0, 9, 0);
            row.Put(Label(album ? song.Original : song.Artist, 13, false, "sub"), 3).Margin = new(0, 0, 9, 0);
            if (!album) row.Put(Label(song.Album, 13, false, "sub"), 4).Margin = new(0, 0, 9, 0);
            ToolTip.SetTip(row, song.Title + " · " + song.Artist + " · " + song.Album);
            row.Put(Label(song.Missing ? "Offline" : Time(song.Seconds), 13, false, "sub").Style("duration"), 5);
            var pick = new CheckBox { MinWidth = 28, HorizontalAlignment = HorizontalAlignment.Center,
                IsChecked = choices.Selected.Contains(index) }.Style("selectTrack");
            Avalonia.Automation.AutomationProperties.SetName(pick, "Select " + song.Title);
            pick.Click += (_, _) => ToggleRow(choices, index, false);
            row.Put(pick, 5);
            if (song.Missing) row.Opacity = .78;
            Button dots = null!;
            dots = ButtonOf(Icon(37, 17), () =>
            {
                var options = new List<(string, Action)>
                {
                    ("Play", () => Play(index)),
                    ("Play next", () => Run(() => player.Add(song, true))),
                    ("Add to queue", () => Run(() => player.Add(song, false))),
                    ("Select tracks", () => ToggleRow(choices, index, false)),
                    ("Add to playlist…", () => ChooseTargets(SelectedBatch(choices, index))),
                    ("View album", () => Go("Album", song.AlbumKey)),
                    ("Listening history", () => Go("History", "Tracks/" + song.Id))
                };
                if (song.Missing) options.Insert(0, ("Locate file…", () => MissingDialog([song])));
                if (mix != null)
                {
                    options.Add(("Move up", () => MoveEntries(mix, new(), index, index - 1)));
                    options.Add(("Move down", () => MoveEntries(mix, new(), index, index + 1)));
                    options.Add(("Remove from playlist", () => RemoveEntries(mix, [index])));
                }
                Menu(dots, options.ToArray());
            }, "icon", "Track options · " + song.Title);
            dots.Opacity = .65;
            row.Put(dots, 6);
            row.Background = Brushes.Transparent;
            row.Tag = new Site("", Take: () => SelectedBatch(choices, index), Group: choices, Index: index, Order: mix);
            Avalonia.Automation.AutomationProperties.SetName(row, song.Title + " · " + song.Artist + (song.Missing ? " · Offline" : ""));
            return row;
        }, Play);
        activeRows = list;
        list.ContainerPrepared += (_, e) => MarkRow((ListBoxItem)e.Container, choices, e.Index);
        if (player.Current != null) list.SelectedIndex = Array.IndexOf(tracks, player.Current);
        table.Put(list, 0, 1);
        var panel = Panel(table);
        panel.Padding = new(mix == null ? 17 : 8, headerVisible ? 0 : 10, 12, 10);
        return panel;
    }
}
