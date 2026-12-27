namespace Opal;

// Keep the list backed by lightweight indices. WPF creates visuals only for visible rows.
internal sealed partial class SongList : ListBox
{
    readonly Func<int, FrameworkElement> build;
    internal SongList(int count, Func<int, FrameworkElement> factory)
    {
        build = factory;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(this, ScrollBarVisibility.Auto);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        ItemsSource = Enumerable.Range(0, count).ToArray();
    }
    protected override void PrepareContainerForItemOverride(DependencyObject container, object item)
    {
        base.PrepareContainerForItemOverride(container, item);
        var row = (ListBoxItem)container;
        row.Focusable = false;
        row.Padding = new Thickness(0);
        row.BorderThickness = new Thickness(0);
        row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        row.Content = build((int)item);
        if ((int)item == sourceIndex && row.Content is Grid grid) HighlightSource(grid);
    }
}
internal sealed class TrackLine(Song track, Button target, TextBlock title, TextBlock length) : Grid
{
    bool selected;
    bool playing;
    internal void Select(bool on)
    {
        selected = on;
        target.Background = selected || playing ? BrushOf(Selected) : Brushes.Transparent;
    }
    internal void Mark(string? current)
    {
        length.Text = track.Missing ? "Missing" : Shell.Clock(track.Seconds);
        length.Foreground = BrushOf(track.Missing ? WarningInk : Muted);
        playing = current == track.Id;
        Select(selected);
        title.Foreground = BrushOf(current == track.Id ? Accent : Ink);
    }
}

internal partial class Shell
{
    string trackSort = "Title", albumSort = "Recently added";
    int recentOffset;
    double BodyWidth => Math.Clamp(host.ActualWidth, 860, ContentWidth);
    static readonly string[] tabs = { "Albums", "Tracks", "Artists", "Genres", "Playlists" };
    partial void NewPlaylist(Song[] add);
    partial void AddToList(Song[] items);
    partial void ListActions(List<(string, Action)> actions, int index);
    partial void MoveEntry(int from, int to);
    static Grid Pair(UIElement first, UIElement second)
    {
        var g = Cols("*", "a");
        Place(g, first);
        Place(g, second, 0, 1);
        return g;
    }
    static Grid FillBelow(UIElement top, UIElement body, int gap = 22)
    {
        var g = Rows("a", "*");
        Place(g, Pad(top, 0, 0, 0, gap));
        Place(g, body, 1);
        return g;
    }
    static string Len(IEnumerable<Song> items)
    {
        var span = TimeSpan.FromSeconds(items.Sum(s => s.Seconds));
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}" : Clock(span.TotalSeconds);
    }
    static IOrderedEnumerable<Song> InOrder(IEnumerable<Song> list) => list.OrderBy(s => s.GroupRelease != "").ThenBy(s => s.Disc).ThenBy(s => s.Number).ThenBy(s => s.Title);
    Song[] AlbumSongs(string key) => InOrder(songs.Where(x => x.AlbumKey == key)).ToArray();
    static IEnumerable<Song> Albums(IEnumerable<Song> source) => source.GroupBy(x => x.AlbumKey).Select(g => g.OrderBy(s => s.Missing).ThenBy(s => s.Disc).ThenBy(s => s.Number).First());
    void Album(Song s) => Navigate("Album", s.AlbumKey);
    void FocusRank(string kind)
    {
        if (kind == "Tracks")
            trackSort = "Most played";
        if (kind == "Albums")
            albumSort = "Most played";
        Navigate(kind, kind == "Artists" ? "#rank" : "");
    }
    FrameworkElement Rank(string kind)
    {
        var groups = songs.GroupBy(x => kind == "Artists" ? x.AlbumArtist : kind == "Albums" ? x.AlbumKey : x.Id)
            .Select(g => (s: g.First(), n: g.Sum(x => x.Plays))).Where(p => p.n > 0)
            .OrderByDescending(p => p.n).ThenBy(p => p.s.Title).Take(5);
        var grid = Rows("48", "*", "36");
        grid.Height = 266;
        Place(grid, T("Top " + kind, 30, 700));
        var stack = V();
        stack.VerticalAlignment = VerticalAlignment.Center;
        int index = 0;
        foreach (var (s, n) in groups)
        {
            var label = kind == "Artists" ? s.AlbumArtist : kind == "Albums" ? s.Album : s.Title;
            var row = Cols("34", "*", "a");
            Place(row, T((++index) + ".", 17, 400, Muted));
            Place(row, Pad(T(label, 18, 500), 0, 0, 10, 0), 0, 1);
            Place(row, T($"{n:N0} " + (n == 1 ? "listen" : "listens"), 17, 400, Muted), 0, 2);
            stack.Children.Add(Btn(row, () => { if (kind == "Artists") Navigate("Artists", s.AlbumArtist); else if (kind == "Albums") Album(s); else PlayTrack([s]); }, label, 35));
        }
        if (index == 0)
            stack.Children.Add(T("No completed plays yet", 17, 400, Muted));
        Place(grid, stack, 1);
        var link = Link("View All", () => FocusRank(kind));
        link.HorizontalAlignment = HorizontalAlignment.Left;
        Place(grid, link, 2);
        return Card(grid, 30);
    }
    FrameworkElement Tile(Song s, double width, string? caption = null)
    {
        var el = V(Art(s.Cover, width), Space(9), T(s.Album, 19, 500), Space(2), T(caption ?? s.AlbumArtist, 17, 400, Muted));
        el.Width = width;
        var tile = Center(Btn(el, () => Album(s), s.Album + " · " + s.AlbumArtist, width: width));
        return HoverPage(DragFrom(tile, () => new(AlbumSongs(s.AlbumKey), [])), s.Album, () => Album(s));
    }
    FrameworkElement PlaylistTile(Mix mix, double width)
    {
        string caption = $"Playlist · {mix.Keys.Count} " + (mix.Keys.Count == 1 ? "track" : "tracks");
        var el = V(Mosaic(mix, width), Space(9), T(mix.Name, 19, 500), Space(2), T(caption, 17, 400, Muted));
        el.Width = width;
        var tile = Center(Btn(el, () => Navigate("Playlists", mix.Name), mix.Name + " · Playlist", width: width));
        return PlaylistTarget(DragFrom(tile, () => new(Entries(mix), [mix])), mix);
    }
    FrameworkElement Recents()
    {
        var albums = songs.Where(s => s.Recent > 0).OrderByDescending(s => s.Recent).DistinctBy(s => s.AlbumKey)
            .Select(s => (s.Recent, Album: (Song?)s, Playlist: (Mix?)null));
        var playlists = VisibleMixes.Where(m => m.Recent > 0)
            .Select(m => (m.Recent, Album: (Song?)null, Playlist: (Mix?)m));
        var list = playlists.Concat(albums).OrderByDescending(x => x.Recent).ToArray();
        var prev = IconButton(26, "Previous recents", () => { recentOffset = Math.Max(0, recentOffset - 6); Render(); });
        var next = IconButton(27, "Next recents", () => { recentOffset += 6; Render(); });
        if (recentOffset >= list.Length)
            recentOffset = 0;
        prev.IsEnabled = recentOffset > 0;
        next.IsEnabled = recentOffset + 6 < list.Length;
        var recents = V(Pair(T("Recents", 30, 700), H(IconButton(25, "All albums", () => Navigate("Albums")), Gap(7), prev, Gap(5), next)), Space(21));
        var strip = Cols("*", "*", "*", "*", "*", "*");
        var width = Math.Floor((BodyWidth - 88 - 5 * 24 - 8) / 6);
        for (int i = 0; i < Math.Min(6, list.Length - recentOffset); i++)
        {
            var item = list[i + recentOffset];
            Place(strip, item.Playlist is Mix mix ? PlaylistTile(mix, width) : Tile(item.Album!, width), 0, i);
        }
        if (list.Length == 0)
            recents.Children.Add(T("Albums and playlists will appear here as you listen.", 18, 400, Muted));
        else
            recents.Children.Add(strip);
        var top = Card(recents, 0);
        top.Padding = new Thickness(37, 20, 37, 23);
        return top;
    }
    FrameworkElement Empty() => Card(V(T("Your music library", 34, 700), Space(12), T("Import from Windows Media Player Legacy or choose a music folder.", 18, 400, Muted), Space(28), H(ActionButton("Set up library", () => Navigate("Settings"), true))), 40);
    FrameworkElement TabBar()
    {
        var row = H(T("Library", 38, 700), Gap(38));
        row.Height = 55;
        foreach (var tab in tabs)
        {
            var selected = page == tab;
            var box = Pad(T(tab, 20, selected ? 650 : 500, selected ? Ink : Muted), 0, 8, 0, 9);
            box.BorderThickness = new Thickness(0, 0, 0, 3);
            box.BorderBrush = selected ? BrushOf(Accent) : Brushes.Transparent;
            var button = Btn(box, () => Navigate(tab), tab);
            row.Children.Add(HoverPage(button, tab, selected ? null : () => Navigate(tab),
                tab == "Playlists" ? ChooseTargets : null));
            row.Children.Add(Gap(30));
        }
        if (page == "Playlists")
            return Pair(row, HoverPage(ActionButton("New playlist", () => NewPlaylist([]), true),
                "New playlist", null, batch => NewPlaylist(batch.Tracks)));
        if (page != "Tracks" && page != "Albums")
            return row;
        var title = page == "Tracks" ? trackSort : albumSort;
        var sort = Btn(H(T(title, 17, 400, Muted), Gap(9), Glyph(44, Muted)), () =>
        {
            var options = new[] { "Title", "Artist", "Recently added", "Most played", "Duration" };
            Menu(options.Select(x => (x, (Action)(() => { if (page == "Tracks") trackSort = x; else albumSort = x; Render(); }))).ToArray());
        }, "Sort options", 42, surface: true);
        sort.Padding = new Thickness(12, 0, 12, 0);
        return Pair(row, sort);
    }
    FrameworkElement Collection(IEnumerable<Song> collection, double width, int cols = 6, bool years = false)
    {
        var row = V();
        var items = collection.ToArray();
        int count = Math.Max(2, Math.Min(cols, (int)(width / 149)));
        double size = Math.Floor((width - 10 - (count - 1) * 24) / count);
        foreach (var batch in items.Chunk(count))
        {
            var line = Cols(Enumerable.Repeat("*", count).ToArray());
            int i = 0;
            foreach (var s in batch)
                Place(line, Tile(s, size, years ? s.Year : null), 0, i++);
            row.Children.Add(line);
            row.Children.Add(Space(33));
        }
        return row;
    }
    FrameworkElement AlbumGrid()
    {
        var groups = songs.GroupBy(s => s.AlbumKey);
        var sorted = albumSort switch
        {
            "Title" => groups.OrderBy(g => g.First().Album),
            "Artist" => groups.OrderBy(g => g.First().AlbumArtist),
            "Most played" => groups.OrderByDescending(g => g.Sum(s => s.Plays)),
            "Duration" => groups.OrderByDescending(g => g.Sum(s => s.Seconds)),
            _ => groups.OrderByDescending(g => g.Max(s => s.Added))
        };
        return Scroll(Collection(sorted.Select(g => g.First()), BodyWidth));
    }
    internal static Song[] SortSongs(IEnumerable<Song> items, string sort) => (sort switch
    {
        "Artist" => items.OrderBy(x => x.Artist).ThenBy(x => x.Title),
        "Recently added" => items.OrderByDescending(x => x.Added),
        "Most played" => items.OrderByDescending(x => x.Plays),
        "Duration" => items.OrderByDescending(x => x.Seconds),
        _ => items.OrderBy(x => x.Title)
    }).ToArray();
    void TrackMenu(Song[] items, int i, bool playlist)
    {
        var s = items[i];
        var options = new List<(string, Action)>{
            ("Play now",()=>PlayTrack(items,i, playlist ? CurrentMix : null)),
            ("Play next", () =>
            {
                if (s.Missing || active == null) PlayTrack([s], playlist: playlist ? CurrentMix : null);
                else { queue.Insert(0, s); ChangeQueue(); }
            }),
            ("Add to queue", () =>
            {
                if (s.Missing) MissingDialog([s], s.Title);
                else { queue.Add(s); ChangeQueue(); }
            }),
            ("Add to playlist…",()=>AddToList([s])),
            ("Open album",()=>Album(s)),
            ("View artist",()=>Navigate("Artists",s.AlbumArtist)),
            ("Track information",()=>Info($"{s.Title}\n{s.Original}\n{s.Artist} · {s.Album}\nDisc {s.Disc} · Track {s.Number} · {s.Genre}\n{s.Plays:N0} lifetime plays\n\n{s.Path}"))
        };
        if (playlist)
            ListActions(options, i);
        Menu(options.ToArray());
    }
    FrameworkElement Table(Song[] items, bool album = false, bool headers = true, bool playlist = false)
    {
        if (items.Length == 0)
            return Card(T("No tracks here yet", 18, 400, Muted));
        Mix[] sources = playlist && CurrentMix is Mix source ? [source] : [];
        var group = tableChoices = BindChoices(new Choices("track", items.Select(s => s.Id).ToArray(),
            indices => new(indices.Select(i => items[i]).ToArray(), sources)));
        bool multidisc = album && items.Any(x => x.Disc > 1);
        Grid LineGrid() => album ? Cols(multidisc ? "88" : "60", "*", "*", "80", "50") : Cols(playlist ? "108" : "78", "1.18*", "*", "*", "80", "50");
        FrameworkElement Row(int i)
        {
            var s = items[i];
            var row = LineGrid();
            row.Height = 63;
            if (album)
            {
                var label = (s.Number == 0 ? (uint)(i + 1) : s.Number).ToString();
                if (s.GroupRelease != "" && items.Any(x => x.Number == s.Number && x != s))
                    label = "+" + label;
                else if (multidisc)
                    label = s.Disc + "·" + label;
                Place(row, Center(T(label, 16, 400, Muted)));
            }
            else if (playlist)
            {
                var albumCell = Cols("36", "*");
                Place(albumCell, Grip());
                Place(albumCell, Art(s.Cover, 46, 4), 0, 1);
                Place(row, albumCell);
            }
            else
                Place(row, Art(s.Cover, 46, 4));
            var title = T(s.Title, 19, 500);
            Place(row, Pad(title, 0, 0, 13, 0), 0, 1);
            Place(row, Pad(T(album ? s.Original : s.Artist, 17, 400, Muted), 0, 0, 12, 0), 0, 2);
            if (!album)
                Place(row, Pad(T(s.Album, 17, 400, Muted), 0, 0, 12, 0), 0, 3);
            var length = T("", 17);
            Place(row, Center(length), 0, album ? 3 : 4);
            var button = Btn(row, () => PlayTrack(items, i, playlist ? CurrentMix : null), s.Title + " · " + s.Plays + " listens", 63, surface: true);
            var line = new TrackLine(s, button, title, length);
            line.Mark(song?.Id);
            Place(line, button);
            AddCheck(line, length, group, i, s.Title);
            DragFrom(line, () => group.Take(i), group, i, playlist);
            var dots = IconButton(37, "Track options", () => TrackMenu(items, i, playlist));
            dots.Name = "RowOptions";
            dots.HorizontalAlignment = HorizontalAlignment.Right;
            dots.Margin = new Thickness(0, 0, 5, 0);
            Place(line, dots);
            line.MouseRightButtonUp += (_, _) => TrackMenu(items, i, playlist);
            return line;
        }
        var list = new SongList(items.Length, Row);
        if (playlist) list.EnableReorder((from, to) =>
        {
            if (CurrentMix is not Mix mix || (group.Selected.Contains(from) && group.Selected.Contains(to))) return;
            PreserveOrderScroll(() =>
            {
                mix.MoveSelected(group.Selected, from, to);
                selection = null;
                Save(mix);
            });
        });
        if (!headers)
            return Card(list, 14);
        var labels = LineGrid();
        labels.Height = 44;
        var columns = album ? new[] { multidisc ? "Disc · #" : "#", "Display title", "Title", "Length" } : new[] { "", "Title", "Artist", "Album", "Length" };
        for (int i = 0; i < columns.Length; i++)
            Place(labels, T(columns[i], 16, 500, Muted), 0, i);
        var card = Card(FillBelow(V(labels, Box(null, Line, 0, double.NaN, 1)), list, 5), 22);
        card.Padding = new Thickness(22, 6, 22, 12);
        return card;
    }
    FrameworkElement AlbumDetail()
    {
        var items = AlbumSongs(detail);
        if (items.Length == 0)
            return Empty();
        var a = items[0];
        var badge = AvailabilityBadge(a.Album, items);
        var cover = Math.Min(434, Math.Floor(BodyWidth * .32) - 18);
        var play = ActionButton("Play album", () => StartCollection(items, false), true);
        var random = ActionButton("Shuffle", () => StartCollection(items, true), id: 1);
        var add = ActionButton("Add to playlist", () =>
        {
            if (selection is Choices group) ChooseTargets(group.Collect(group.Selected.Rows));
            else AddToList(items);
        });
        play.Padding = random.Padding = add.Padding = new Thickness(8, 0, 8, 0);
        bool compact = cover < 370;
        var actions = compact ? Cols("*", "8", "*") : Cols("*", "8", "*", "8", "1.25*");
        Place(actions, play);
        Place(actions, random, 0, 2);
        if (!compact) Place(actions, add, 0, 4);
        var art = DragFrom(AlbumArt(a, cover, 10), () => new(items, []));
        art.Cursor = Cursors.Hand;
        art.ToolTip = "Drag album to a playlist";
        var side = V(art, Space(20), DragFrom(T(a.Album, 38, 700), () => new(items, [])), Space(6), LeftAligned(Btn(T(a.AlbumArtist, 23, 500), () => Navigate("Artists", a.AlbumArtist))), Space(12),
            T(string.Join("   ·   ", new[] { a.Year, a.Genre, $"{items.Length} tracks", Len(items) }.Where(x => x.Length > 0)), 17, 400, Muted), Space(22),
            compact ? V(actions, Space(8), add) : actions);
        var body = Cols((cover + 18).ToString(), "30", "*");
        Place(body, Scroll(side));
        Place(body, Table(items, true), 0, 2);
        var tools = H();
        if (assets.ApplicationId != "")
        {
            tools.Children.Add(Link("Discord artwork", () => EditDiscordArtwork(Mapping.For(a), a)));
            tools.Children.Add(Gap(22));
        }
        tools.Children.Add(ActionButton("Edit metadata", () => EditAlbum(items)));
        return FillBelow(Pair(H(T("Album", 38, 700), Gap(18), badge), tools), body, 24);
    }
    FrameworkElement SplitView(IEnumerable<(string name, int count)> entries, string selected, Action<string> choose, FrameworkElement right)
    {
        var left = V();
        var lists = page == "Playlists" ? VisibleMixes.ToArray() : [];
        var choices = lists.Length == 0 ? null : BindChoices(new Choices("playlist", lists.Select(m => m.Name).ToArray(), indices =>
        {
            var sources = indices.Select(i => lists[i]).ToArray();
            return new(sources.SelectMany(Entries).ToArray(), sources);
        }));
        int index = 0;
        foreach (var (name, n) in entries)
        {
            var count = T(n.ToString(), 16, 400, Muted);
            if (choices != null) { count.MinWidth = 29; count.TextAlignment = TextAlignment.Right; }
            var b = Btn(Pad(Pair(T(name, 19, 500, name == selected ? Accent : Ink), count), 15, 0), () => choose(name), name, 56, surface: true);
            if (name == selected)
                b.Background = BrushOf(Selected);
            if (choices != null)
            {
                int i = index++;
                var line = new Grid();
                Place(line, b);
                AddCheck(line, count, choices, i, name, true);
                left.Children.Add(PlaylistTarget(DragFrom(line, () => choices.Take(i), choices, i), lists[i]));
            }
            else left.Children.Add(HoverPage(b, name, name == selected ? null : () => choose(name)));
            left.Children.Add(Space(4));
        }
        var body = Cols(BodyWidth > 1100 ? "282" : "222", "32", "*");
        var scroll = (ScrollViewer)Scroll(left);
        if (choices != null) playlistScroll = scroll;
        Place(body, Card(scroll, 12));
        Place(body, right, 0, 2);
        return body;
    }
    FrameworkElement Facets(bool artists)
    {
        var groups = songs.GroupBy(s => artists ? s.AlbumArtist : s.Genre).OrderBy(g => g.Key).ToList();
        if (groups.Count == 0)
            return Empty();
        if (detail == "#rank")
            groups = groups.OrderByDescending(g => g.Sum(x => x.Plays)).ToList();
        var entries = groups.Select(g => (name: g.Key, count: Albums(g).Count())).ToList();
        if (!artists)
            entries.Insert(0, ("All genres", Albums(songs).Count()));
        string name = entries.Any(x => x.name == detail) ? detail : entries[0].name;
        var right = V();
        double width = BodyWidth - (BodyWidth > 1100 ? 314 : 254);
        foreach (var group in groups.Where(g => g.Key == name || !artists && name == "All genres"))
        {
            var albums = Albums(group).OrderByDescending(x => x.Year).ToArray();
            right.Children.Add(H(T(group.Key, artists ? 36 : 28, 700), Gap(18), T(artists ? $"{albums.Length} albums" : "", 17, 400, Muted)));
            right.Children.Add(Space(19));
            right.Children.Add(Collection(albums, width, artists ? 5 : 6, artists));
        }
        if (artists)
        {
            var contributors = songs.Where(s => s.AlbumArtist != name && (s.Credits.Contains(name, StringComparison.OrdinalIgnoreCase) || s.Artist.Contains(name, StringComparison.OrdinalIgnoreCase) || s.AlbumArtist.Split(new[] { " × ", "; ", " & " }, StringSplitOptions.None).Contains(name))).ToArray();
            if (contributors.Length > 0)
            {
                right.Children.Add(T("Contributing tracks", 28, 700));
                right.Children.Add(Space(14));
                var table = Table(contributors, false, false);
                table.Height = Math.Min(390, contributors.Length * 63 + 30);
                right.Children.Add(table);
            }
        }
        return SplitView(entries, name, key => Navigate(page, key), Scroll(right));
    }
    internal static Song[] Find(IEnumerable<Song> tracks, string text) => tracks.Where(s => s.Search.Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
    FrameworkElement Results()
    {
        var result = Find(songs, query).OrderByDescending(s => s.Title.Equals(query, StringComparison.OrdinalIgnoreCase) || s.Original.Equals(query, StringComparison.OrdinalIgnoreCase)).ThenByDescending(s => s.AlbumArtist.Equals(query, StringComparison.OrdinalIgnoreCase)).ThenByDescending(s => s.AlbumArtist.StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (result.Length == 0)
            return Card(T("No results for “" + query + "”", 24));
        var group = Albums(result);
        var list = Table(result, false, false);
        list.Height = Math.Clamp(result.Length * 64 + 34, 155, Math.Max(340, host.ActualHeight - 522));
        return Scroll(V(Pair(T("Albums", 28, 700), group.Count() > 6 ? Link("View all " + group.Count(), () => Navigate("Matches", query)) : Space(0)), Space(18), Collection(group.Take(6), BodyWidth), T("Songs", 28, 700), Space(14), list));
    }
    partial void LibraryView(ref FrameworkElement? view)
    {
        view = page switch
        {
            "Home" => Home(),
            "Stats" => StatsPage(),
            "Album" => AlbumDetail(),
            "Matches" => FillBelow(T("Albums matching “" + detail + "”", 32, 700), Scroll(Collection(Albums(Find(songs, detail)), BodyWidth))),
            "Search" => Results(),
            "Albums" => FillBelow(TabBar(), AlbumGrid(), 29),
            "Tracks" => FillBelow(TabBar(), Table(SortSongs(songs, trackSort)), 25),
            "Artists" or "Genres" => FillBelow(TabBar(), Facets(page == "Artists"), 25),
            _ => null
        };
    }
}
