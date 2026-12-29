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
        var stack = Stack(19);
        var sections = HomeLayout.Read(db).Visible.ToArray();
        for (int i = 0; i < sections.Length;)
        {
            if (sections[i] == "Recents") { stack.Children.Add(Recents()); i++; continue; }
            var group = sections.Skip(i).Take(BodyWidth < 920 ? 2 : 3).TakeWhile(x => x != "Recents").ToArray();
            var row = GridOf(string.Join(",", Enumerable.Repeat("*", group.Length)));
            row.ColumnSpacing = 26;
            for (int j = 0; j < group.Length; j++) row.Put(TopCard(group[j]), j);
            i += group.Length;
            stack.Children.Add(row);
        }
        return new ScrollViewer { Content = stack };
    }

    Control Recents()
    {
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
        int size = (int)((Math.Min(1420, Math.Max(788, BodyWidth - 62)) - 56) / columns) - 18;
        int index = 0;
        foreach (var album in recent.Skip(offset).Take(columns)) strip.Put(Tile(album, size), index++);
        var box = Panel(Stack(9, heading, recent.Length > 0 ? strip :
            Label("Albums and playlists will appear here as you listen.", 14, false, "sub")));
        box.Padding = new(28, 13, 28, 13);
        return box;
    }

    Control TopCard(string kind)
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
            var action = ButtonOf(line, () => OpenRank(kind, entry.Track), "", $"{entry.Label(kind)} · {entry.Count:N0} listens");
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
        return Panel(stack, 22);
    }

    void EditHome()
    {
        var layout = HomeLayout.Read(db);
        var order = layout.Order.ToList();
        var hidden = layout.Hidden.ToHashSet();
        var rows = Stack(10);
        void Draw(string? focus = null)
        {
            rows.Children.Clear();
            foreach (string key in order)
            {
                var name = HomeLayout.Title(key);
                var index = order.IndexOf(key);
                void Move(int delta)
                {
                    (order[index], order[index + delta]) = (order[index + delta], order[index]);
                    Draw(key);
                }
                var up = ButtonOf(Glyph("M4 12 L10 6 L16 12", 14), () => Move(-1), "icon", "Move " + name + " up");
                var down = ButtonOf(Glyph("M4 6 L10 12 L16 6", 14), () => Move(1), "icon", "Move " + name + " down");
                up.IsEnabled = index > 0;
                down.IsEnabled = index < order.Count - 1;
                var toggle = new ToggleSwitch
                {
                    IsChecked = !hidden.Contains(key), IsEnabled = hidden.Contains(key) || hidden.Count < order.Count - 1,
                    OnContent = "", OffContent = "", MinWidth = 52
                };
                Avalonia.Automation.AutomationProperties.SetName(toggle, "Show " + name);
                toggle.Click += (_, _) => { if (!hidden.Add(key)) hidden.Remove(key); Draw(key); };
                rows.Children.Add(Pair(Label(name), Line(8, up, down, toggle)));
                if (focus == key) (toggle.IsEnabled ? (Control)toggle : up.IsEnabled ? up : down).Focus(NavigationMethod.Tab);
            }
        }
        Draw();
        var reset = ButtonOf("Reset layout", () => { order = HomeLayout.Default.Order.ToList(); hidden.Clear(); Draw(); });
        Dialog("Home layout", Stack(16, Explanation("Use the arrows to reorder. Keep at least one section visible."), rows,
            Pair(reset, Actions("Save layout", () => Run(() =>
            {
                db.Put("homeLayout", new HomeLayout(order.ToArray(), hidden.ToArray()));
                Dismiss();
                Go("Home");
            })))), 530);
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
        var input = Field("Local folder path");
        input.MinWidth = 330;
        var smaller = ButtonOf("−", () => SetZoom(zoom - 5), "outline", "Zoom out");
        var larger = ButtonOf("+", () => SetZoom(zoom + 5), "outline", "Zoom in");
        smaller.IsEnabled = zoom > 70;
        larger.IsEnabled = zoom < 100;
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
            Content = Stack(16, Label("Settings", 28, true), Label("Appearance", 19, true), Panel(Stack(14,
                    Row("Theme", choose), Row("Interface size", Line(9, smaller, Label(zoom + "%"), larger,
                        ButtonOf("Reset", () => SetZoom(75), "outline"))),
                    Row("Scroll speed", WheelControls()),
                    Row("Home layout", ButtonOf("Customize", EditHome, "outline")),
                    Row("Navigation and playback", ButtonOf("Keyboard shortcuts", Shortcuts, "outline"))), 22),
                Label("Music folders", 19, true), Panel(paths, 22),
                Label("Library data", 19, true), Panel(Stack(12,
                    Row("Unavailable tracks", Line(9, ButtonOf("Review matches", ReviewLinks, "outline"),
                        ButtonOf("Check files", async () => await Reload(), "outline"),
                        ButtonOf("Locate tracks…", () => MissingDialog(songs), "outline"))),
                    Row("Track details and lifetime play counts", ButtonOf("Export CSV", ExportDialog, "outline"))), 22),
                Label("Listening preview", 19, true),
                Panel(Stack(8, Label($"{TrackCount(songs.Length)}   ·   {songs.Count(s => s.Missing):N0} offline   ·   {(OperatingSystem.IsWindows() ? "Windows Media" : "LibVLC")}"),
                    Label("Profile stored separately from the Windows library", 14, false, "sub"),
                    new SelectableTextBlock { Text = db.Root, TextWrapping = TextWrapping.Wrap }), 22))
        };
    }
}
