namespace Opal;

internal sealed class Mix
{
    public string Name = "", Source = "", Description = "", Cover = "";
    public bool Edited, Deleted;
    public long Recent;
    public List<string> Keys = new();
    internal static string[] Unique(IEnumerable<string> existing, IEnumerable<string> incoming)
    {
        var seen = existing.ToHashSet();
        return incoming.Where(seen.Add).ToArray();
    }
    public void Append(IEnumerable<string> incoming, bool keep)
    {
        Keys.AddRange(keep ? incoming : Unique(Keys, incoming));
        Edited = true;
    }
    public void Move(int from, int to)
    {
        if (from < 0 || from >= Keys.Count || to < 0 || to >= Keys.Count)
            return;
        string id = Keys[from];
        Keys.RemoveAt(from);
        Keys.Insert(to, id);
        Edited = true;
    }
    // Reorder by position, including repeated IDs, using the same insertion edge
    // as the single-row indicator. Dropping onto the selection is a no-op.
    internal void MoveSelected(RowSelection selected, int from, int to)
    {
        if (!selected.Contains(from) || selected.Count <= 1) { Move(from, to); return; }
        if (to < 0 || to >= Keys.Count || selected.Contains(to)) return;
        var indices = selected.Rows;
        var block = indices.Select(i => Keys[i]).ToArray();
        int insert = to + (from < to ? 1 : 0) - indices.Count(i => i < to);
        int index = 0;
        Keys.RemoveAll(_ => selected.Contains(index++));
        Keys.InsertRange(insert, block);
        Edited = true;
    }
    public static List<Mix> Read(Library db)
    {
        var result = db.Get("mixes", new List<Mix>());
        foreach (var (name, keys) in db.Get("wmpLists", new Dictionary<string, string[]>()))
        {
            var item = result.FirstOrDefault(m => m.Source == name);
            if (item == null)
            {
                string title = name;
                while (result.Any(m => m.Name == title && !m.Deleted))
                    title += " (WMPL)";
                item = new()
                {
                    Source = name,
                    Name = title
                };
                result.Add(item);
            }
            if (!item.Edited && !item.Deleted)
                item.Keys = keys.ToList();
        }
        return result;
    }
}
internal partial class Shell
{
    List<Mix> mixes = new();
    Mix? playingMix;
    void RecordPlaylistPlay(long utc)
    {
        if (playingMix is not { Deleted: false } mix || song == null ||
            !mix.Keys.Any(key => key == song.Id || indexById.GetValueOrDefault(key)?.Id == song.Id))
            return;
        mix.Recent = utc;
        db.Put("mixes", mixes);
        recentOffset = 0;
    }
    Dictionary<string, Song> indexById = new();
    IEnumerable<Mix> VisibleMixes => mixes.Where(m => !m.Deleted);
    Mix? CurrentMix => VisibleMixes.FirstOrDefault(m => m.Name == detail) ?? VisibleMixes.FirstOrDefault();
    partial void ReloadLists()
    {
        mixes = Mix.Read(db);
        playingMix = VisibleMixes.FirstOrDefault(m => m.Name == playingMix?.Name);
        db.Put("mixes", mixes);
        indexById = songs.ToDictionary(s => s.Id);
        var aliases = db.Links().Where(x => x.Accepted).ToDictionary(x => x.Old, x => x.New);
        foreach (var old in aliases.Keys)
            if (indexById.TryGetValue(Library.Canonical(old, aliases), out var item))
                indexById[old] = item;
    }
    void Save(Mix m, bool open = false)
    {
        m.Edited = true;
        db.Put("mixes", mixes);
        Dismiss();
        if (open)
            Navigate("Playlists", m.Deleted ? "" : m.Name);
        else
            Render();
    }
    Song[] Entries(Mix m) => m.Keys.Select(key => indexById.TryGetValue(key, out var s) ? s : new Song { Id = key, Title = "Unavailable track", Missing = true }).ToArray();
    FrameworkElement Mosaic(Mix m, double size)
    {
        if (File.Exists(m.Cover))
            return Art(m.Cover, size);
        var covers = Entries(m).Select(s => s.Cover).Where(x => x != "").Distinct().Take(4).ToArray();
        if (covers.Length < 2)
            return Art(covers.FirstOrDefault() ?? "", size);
        var grid = Rows("*", "*");
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new());
        for (int i = 0; i < 4; i++)
            Place(grid, Art(covers[i % covers.Length], size / 2, 0), i / 2, i % 2);
        grid.Clip = new RectangleGeometry(new Rect(0, 0, size, size), 6, 6);
        grid.Width = grid.Height = size;
        return grid;
    }
    partial void PlaylistView(ref FrameworkElement? view)
    {
        if (page != "Playlists")
            return;
        var m = CurrentMix;
        if (m == null)
        {
            view = FillBelow(TabBar(), Card(T("Choose New playlist to start a collection.", 22)));
            return;
        }
        var tracks = Entries(m);
        var small = BodyWidth < 1100;
        var top = Cols(small ? "118" : "188", "*");
        var cover = Center(Btn(Mosaic(m, small ? 100 : 160), () => CoverMenu(m), "Customize playlist", small ? 100 : 160));
        Place(top, DragFrom(cover, () => new(tracks, [m])));
        var play = ActionButton("Play all", () => StartCollection(tracks, false, m), true);
        var random = ActionButton("Shuffle", () => StartCollection(tracks, true, m), id: 1);
        var add = ActionButton("Add songs", () => PickSongs(m));
        if (small) play.Padding = random.Padding = add.Padding = new Thickness(10, 0, 10, 0);
        play.IsEnabled = random.IsEnabled = tracks.Length > 0;
        var controls = H(play, Gap(10), random, Gap(10), add, Gap(18),
            Btn(T("Rename", 18), () => Rename(m)), Gap(9), IconButton(37, "Playlist options", () => CoverMenu(m)));
        var title = DragFrom(T(m.Name, small ? 26 : 36, 700), () => new(tracks, [m]));
        var intro = V(Pair(title, AvailabilityBadge(m.Name, tracks)), Space(7), T($"{tracks.Length} tracks   ·   {Len(tracks)}" + (m.Description == "" ? "" : "   ·   " + m.Description), 17, 400, Muted), Space(small ? 6 : 15), controls);
        intro.VerticalAlignment = VerticalAlignment.Center;
        Place(top, intro, 0, 1);
        var right = FillBelow(top, Table(tracks, false, false, true), small ? 12 : 26);
        right.Background = Brushes.Transparent;
        PlaylistTarget(right, m, false);
        view = FillBelow(TabBar(), SplitView(VisibleMixes.Select(x => (x.Name, x.Keys.Count)), m.Name, x => Navigate("Playlists", x), right), 28);
    }
    void CoverMenu(Mix m) => Menu(
        ("Choose cover…", () =>
        {
            var file = new Microsoft.Win32.OpenFileDialog { Filter = "Artwork|*.jpg;*.png;*.jpeg;*.bmp" };
            if (file.ShowDialog(this) != true)
                return;
            try
            {
                var dir = Directory.CreateDirectory(Path.Combine(Program.Root, "Covers")).FullName;
                var path = Path.Combine(dir, Guid.NewGuid() + Path.GetExtension(file.FileName));
                if (Art(file.FileName, 160).Child != null)
                    throw new IOException("Choose a readable image.");
                File.Copy(file.FileName, path);
                m.Cover = path;
                Save(m);
            }
            catch (Exception ex) { Info(ex.Message); }
        }
    ),
        ("Use automatic cover", () => { m.Cover = ""; Save(m); }
    ),
        ("Edit description…", () => Prompt("Playlist description", "Description", m.Description, "Optional description", "Save", text => { m.Description = text; Save(m); }, _ => true)),
        ("Delete playlist…", () =>
        {
            if (MessageBox.Show(this, "Remove “" + m.Name + "” from Opacity? Your tracks will remain in the library.", Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            {
                m.Deleted = true;
                Save(m, true);
            }
        }
    ));
    bool ValidName(string name, Mix? except = null) => name != "" && !VisibleMixes.Any(m => m != except && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    partial void NewPlaylist(Song[] add) => Prompt("New playlist", "Playlist name", "", "Enter a playlist name", "Create playlist", name =>
    {
        var m = new Mix { Name = name, Keys = add.Select(s => s.Id).ToList() };
        mixes.Add(m);
        Save(m, true);
    }, name => ValidName(name));
    void Rename(Mix m) => Prompt("Rename playlist", "Playlist name", m.Name, "Enter a playlist name", "Save", name => { m.Name = name; Save(m, true); }, name => ValidName(name, m));
    partial void ListActions(List<(string, Action)> actions, int index)
    {
        if (CurrentMix is not Mix m)
            return;
        if (index > 0)
            actions.Add(("Move up", () => MoveEntry(index, index - 1)));
        if (index < m.Keys.Count - 1)
            actions.Add(("Move down", () => MoveEntry(index, index + 1)));
        actions.Add(("Remove from playlist", () => { m.Keys.RemoveAt(index); Save(m); }
        ));
    }
    partial void MoveEntry(int from, int to)
    {
        if (CurrentMix is not Mix m)
            return;
        PreserveOrderScroll(() => { m.Move(from, to); Save(m); });
    }
    void Append(Mix m, Song[] tracks) => CopyTo(new(tracks, []), [m]);
    partial void AddToList(Song[] items)
    {
        if (items.Length == 0)
            return;
        var a = items[0];
        var list = V();
        foreach (var m in VisibleMixes)
        {
            var row = Cols("66", "*", "a");
            Place(row, Mosaic(m, 48));
            Place(row, T(m.Name, 19, 500), 0, 1);
            Place(row, H(T(m.Keys.Count + " tracks", 17, 400, Muted), Gap(20), Glyph(47)), 0, 2);
            list.Children.Add(Btn(Pad(row, 10, 0, 16, 0), () => Append(m, items), m.Name, 72, surface: true));
        }
        var scroll = Scroll(list);
        scroll.Height = Math.Min(360, Math.Max(100, frame.ActualHeight - 365));
        var summary = Cols("74", "*");
        Place(summary, Art(a.Cover, 58));
        Place(summary, V(T(items.Length > 1 ? a.Album : a.Title, 21, 500), Space(5), T(a.AlbumArtist + "   ·   " + items.Length + " tracks", 17, 400, Muted)), 0, 1);
        var create = ActionButton("New playlist", () => NewPlaylist(items));
        create.HorizontalAlignment = HorizontalAlignment.Left;
        Dialog("Add to playlist", V(summary, Space(18), Rule(), Space(14), scroll, Space(14), Rule(), Space(19), Pair(create, Btn(T("Cancel"), Dismiss))), 828);
    }
    void PickSongs(Mix m)
    {
        var searchBox = Field("");
        var panel = new Grid { Height = Math.Min(420, Math.Max(125, frame.ActualHeight - 297)) };
        var picked = new List<Song>();
        var submit = ActionButton("Add songs", () => Append(m, picked.ToArray()), true);
        void Label()
        {
            submit.IsEnabled = picked.Count > 0;
            ((TextBlock)submit.Content).Text = picked.Count == 1 ? "Add 1 song" : $"Add {picked.Count} songs";
        }
        void Filter()
        {
            var matches = Find(songs, searchBox.Text.Trim()).OrderBy(s => s.Title).ToArray();
            panel.Children.Clear();
            if (matches.Length == 0)
            {
                Place(panel, T("No matching songs", 18, 400, Muted));
                return;
            }
            Place(panel, new SongList(matches.Length, i =>
            {
                var s = matches[i];
                var row = Cols("45", "65", "*", "*", "76");
                var check = new Grid();
                Place(row, check);
                Place(row, Art(s.Cover, 46), 0, 1);
                Place(row, Pad(T(s.Title, 19, 500), 0, 0, 12, 0), 0, 2);
                Place(row, T(s.Artist, 17, 400, Muted), 0, 3);
                Place(row, T(Clock(s.Seconds), 17, 400, Muted), 0, 4);
                var b = Btn(row, () => { }, s.Title, 64, surface: true);
                b.Margin = new Thickness(0, 3, 8, 3);
                void Update()
                {
                    bool on = picked.Contains(s);
                    b.Background = on ? BrushOf(Selected) : Brushes.Transparent;
                    check.Children.Clear();
                    Place(check, CheckMark(on));
                }
                b.Click += (_, _) => { if (!picked.Remove(s)) picked.Add(s); Update(); Label(); };
                Update();
                return b;
            }));
        }
        searchBox.TextChanged += (_, _) => Filter();
        Filter();
        Label();
        Dialog("Add to " + m.Name, V(Input(searchBox, "Search songs or artists", true), Space(14), panel, Space(20), Right(H(ActionButton("Cancel", Dismiss), Gap(12), submit))), Math.Min(950, BodyWidth + 24), searchBox);
    }
    partial void DialogChecks(Action<string> capture)
    {
        Navigate("Playlists", Environment.GetEnvironmentVariable("OPACITY_CAPTURE_PLAYLIST") ?? "");
        capture("Playlists");
        NewPlaylist([]);
        capture("New");
        Dismiss();
        if (song != null)
        {
            AddToList(AlbumSongs(song.AlbumKey));
            capture("Add");
            Dismiss();
        }
        if (CurrentMix is Mix m)
        {
            Rename(m);
            capture("Rename");
            Dismiss();
            PickSongs(m);
            capture("Pick");
            Dismiss();
        }
    }
}
