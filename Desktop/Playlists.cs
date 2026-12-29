using Avalonia.Automation;
using Avalonia.Platform.Storage;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    Mix? activeMix;
    Song[] Entries(Mix mix) => mix.Keys.Select(key => byId.GetValueOrDefault(key) ??
        new Song { Id = key, Title = "Unavailable track", Missing = true }).ToArray();

    // Preserve deleted imported lists and commit the entire batch before replacing live objects.
    void EditLists(Action<List<Mix>> edit, string? open = null, string? rename = null, int? focus = null)
    {
        if (busy) { Notify("Wait for the library update to finish."); return; }
        Run(() =>
        {
            var all = Mix.Read(db);
            var visible = all.Where(m => !m.Deleted).ToArray();
            if (visible.Length != mixes.Count || visible.Where((m, i) =>
                m.Name != mixes[i].Name || !m.Keys.SequenceEqual(mixes[i].Keys)).Any())
                throw new IOException("Playlists changed. Refresh the library and try again.");
            edit(all);
            db.Put("mixes", all);
            mixes = all.Where(m => !m.Deleted).ToList();
            if (playingMix != null)
                playingMix = mixes.FirstOrDefault(m => m.Name == (playingMix.Name == rename ? open : playingMix.Name));
            Dismiss();
            if (open != null) Go("Playlists", open); else ShowPage();
            if (focus is int i && activeRows is { ItemCount: > 0 } list)
            {
                list.SelectedIndex = Math.Clamp(i, 0, list.ItemCount - 1);
                Dispatcher.UIThread.Post(() =>
                {
                    if (activeRows != list || closed) return;
                    list.ScrollIntoView(list.SelectedIndex);
                    list.Focus(NavigationMethod.Tab);
                }, DispatcherPriority.Loaded);
            }
        });
    }

    void Edit(Mix source, Action<Mix> change, string? open = null, int? focus = null)
    {
        EditLists(all =>
        {
            var copy = all.Single(m => !m.Deleted && m.Name == source.Name);
            change(copy);
            copy.Edited = true;
        }, open, open == null ? null : source.Name, focus);
    }

    string? CheckName(string name, Mix? except = null) =>
        name.Length == 0 ? "Enter a playlist name." :
        mixes.Any(m => m != except && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ? "That name is already in use." : null;

    void SaveList(Song[] tracks) => Prompt("New playlist", "Playlist name", "", "Create playlist", name =>
        EditLists(all => all.Insert(0, new Mix { Name = name, Keys = tracks.Select(s => s.Id).ToList(), Edited = true }),
            name), name => CheckName(name));

    void Rename(Mix mix) => Prompt("Rename playlist", "Playlist name", mix.Name, "Save",
        name => Edit(mix, m => m.Name = name, name), name => CheckName(name, mix));

    void PlaylistOptions(Button button, Mix mix) => Menu(button,
        ("Add to playlists…", () => ChooseTargets(new(Entries(mix), [mix]))),
        ("Choose cover…", async () =>
        {
            try
            {
                var file = (await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Playlist cover", FileTypeFilter = [new FilePickerFileType("Artwork")
                        { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp"] }]
                })).FirstOrDefault();
                if (file?.TryGetLocalPath() is not string path) return;
                if (!mixes.Contains(mix) || busy) { Notify("Reopen the playlist and try again."); return; }
                using var stream = File.OpenRead(path);
                using var image = Bitmap.DecodeToWidth(stream, 640);
                var dir = Directory.CreateDirectory(Path.Combine(db.Root, "Covers"));
                string target = Path.Combine(dir.FullName, Guid.NewGuid() + ".png");
                image.Save(target, PngBitmapEncoderOptions.Default);
                Edit(mix, m => m.Cover = target);
            }
            catch (Exception ex) { Notify("Could not read cover. " + ex.Message); }
        }),
        ("Use automatic cover", () => Edit(mix, m => m.Cover = "")),
        ("Edit description…", () => Prompt("Playlist description", "Description", mix.Description, "Save",
            value => Edit(mix, m => m.Description = value))),
        ("Delete playlist…", () => Dialog("Delete playlist?", Stack(16,
            Explanation($"Remove “{mix.Name}” from Opacity? Your tracks will stay in the library."),
            Actions("Delete playlist", () => Edit(mix, m => m.Deleted = true, ""))))));

    Control Mosaic(Mix mix, Song[] tracks, int size)
    {
        if (mix.Cover != "") return Cover(mix.Cover, size);
        var covers = tracks.Select(t => t.Cover).Where(c => c != "").Distinct().Take(4).ToArray();
        if (covers.Length < 2) return Cover(covers.FirstOrDefault(), size);
        var grid = GridOf("*,*", "*,*");
        for (int i = 0; i < 4; i++) grid.Put(Cover(covers[i % covers.Length], size / 2), i % 2, i / 2);
        return grid;
    }

    Control PlaylistDetail(Mix mix)
    {
        activeMix = mix;
        var tracks = Entries(mix);
        _ = CheckCollection(tracks);
        int size = BodyWidth < 970 || BodyHeight < 650 ? 84 : BodyWidth < 1200 ? 112 : 128;
        var grid = GridOf($"{size},*");
        grid.ColumnSpacing = 12;
        Button cover = null!, options = null!;
        cover = ButtonOf(Mosaic(mix, tracks, size), () => PlaylistOptions(cover, mix), "", "Customize playlist");
        cover.Padding = new(0);
        grid.Put(cover);
        var title = Label(mix.Name, size < 100 ? 21 : 26, true);
        ToolTip.SetTip(title, mix.Name);
        options = ButtonOf(Icon(37, 17), () => PlaylistOptions(options, mix), "icon", "Playlist options");
        var play = ButtonOf("Play all", () => PlayAll(tracks), "major");
        var shuffle = ButtonOf("Shuffle", () => PlayAll(tracks, true), "outline");
        play.IsEnabled = shuffle.IsEnabled = tracks.Length > 0;
        var actions = Line(6, play, shuffle, ButtonOf("Add songs", () => PickSongs(mix), "outline"),
            ButtonOf("Rename", () => Rename(mix)), options);
        foreach (var button in actions.Children.OfType<Button>()) button.Padding = new(8, 4);
        string desc = $"{TrackCount(tracks.Length)}   ·   {Time(tracks.Sum(t => t.Seconds))}" +
            (mix.Description == "" ? "" : "   ·   " + mix.Description);
        var summary = Label(desc, 13, false, "sub");
        ToolTip.SetTip(summary, desc);
        grid.Put(Stack(size < 100 ? 2 : 6, Pair(title, MissingBadge(tracks)), summary, actions), 1)
            .VerticalAlignment = VerticalAlignment.Center;
        var detail = PageWith(grid, tracks.Length == 0 ? Panel(Center("No tracks yet", "Choose Add songs or drag tracks here.")) :
            TrackTable(tracks, mix));
        detail.Background = Brushes.Transparent;
        detail.Tag = new Site(mix.Name, Target: mix);
        cover.Tag = title.Tag = new Site("", Take: () => new(tracks, [mix]));
        return detail;
    }

    void PickSongs(Mix mix)
    {
        var search = Field("Search songs");
        var chosen = new HashSet<Song>();
        var sorted = songs.OrderBy(s => s.Title).ToArray();
        var host = GridOf();
        host.Height = Math.Clamp(BodyHeight - 326, 170, 330);
        var actions = Actions("Add songs", () => CopyTo(new(sorted.Where(chosen.Contains).ToArray(), []), [mix]));
        var add = (Button)actions.Children.Last();
        add.IsEnabled = false;
        void Filter()
        {
            host.Children.Clear();
            host.Put(Rows(sorted.Where(s => s.Search.Contains(search.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)).ToArray(), song =>
            {
                var check = new CheckBox { IsChecked = chosen.Contains(song), Content = Stack(1,
                    Label(song.Title), Label(song.Artist + "   ·   " + song.Album, 13, false, "sub")) };
                AutomationProperties.SetName(check, song.Title + " · " + song.Artist);
                check.Click += (_, _) =>
                {
                    if (!chosen.Add(song)) chosen.Remove(song);
                    add.IsEnabled = chosen.Count > 0;
                    add.Content = "Add " + TrackCount(chosen.Count);
                };
                return check;
            }));
        }
        search.TextChanged += (_, _) => Filter();
        Filter();
        Dialog("Add songs", Stack(12, search, host, actions), 590, search);
    }

    sealed record Batch(Song[] Tracks, Mix[] Sources)
    {
        public bool Allows(Mix mix) => !Sources.Contains(mix);
    }

    void ChooseTargets(Batch batch)
    {
        if (batch.Tracks.Length == 0) { Notify("Select tracks first."); return; }
        var chosen = new HashSet<Mix>();
        var targets = mixes.Where(batch.Allows).ToArray();
        var actions = Actions("Add", () => CopyTo(batch, chosen.ToArray()));
        var add = (Button)actions.Children.Last();
        add.IsEnabled = false;
        var list = Rows(targets, mix =>
        {
            var check = new CheckBox { IsChecked = chosen.Contains(mix), Content = mix.Name };
            check.Click += (_, _) =>
            {
                if (!chosen.Add(mix)) chosen.Remove(mix);
                add.IsEnabled = chosen.Count > 0;
                add.Content = chosen.Count <= 1 ? "Add" : $"Add to {chosen.Count} playlists";
            };
            return Pair(check, Label(TrackCount(mix.Keys.Count), 13, false, "sub"));
        });
        list.Height = Math.Min(274, targets.Length * 48);
        Dialog("Add to playlists", Stack(13, Explanation(TrackCount(batch.Tracks.Length)),
            targets.Length > 0 ? list : Label("Create a playlist to add these tracks."),
            Pair(ButtonOf("New playlist", () => SaveList(batch.Tracks), "outline"), actions)), 550);
    }

    void CopyTo(Batch batch, Mix[] targets)
    {
        if (batch.Tracks.Length == 0 || targets.Length == 0 ||
            targets.Any(m => !mixes.Contains(m) || !batch.Allows(m))) return;
        var incoming = batch.Tracks.Select(t => t.Id).ToArray();
        var unique = targets.ToDictionary(m => m.Name, m => Mix.Unique(Entries(m).Select(s => s.Id), incoming));
        int duplicates = unique.Values.Sum(keys => incoming.Length - keys.Length);
        var destination = targets.Length == 1 ? targets[0].Name : $"{targets.Length} playlists";
        void Add(bool keep)
        {
            bool changed = false;
            EditLists(all =>
            {
                foreach (var m in all.Where(m => !m.Deleted && unique.ContainsKey(m.Name)))
                {
                    var ids = keep ? incoming : unique[m.Name];
                    if (ids.Length == 0) continue;
                    m.Append(ids, true);
                    changed = true;
                }
            });
            if (!Overlay.IsVisible) Notify((changed ? "Added to " : "Already in ") + destination);
        }
        if (duplicates == 0) { Add(true); return; }
        Dialog("Already in playlist", Stack(16, Explanation($"{duplicates:N0} duplicate " +
            (duplicates == 1 ? "entry" : "entries") + " in " + destination),
            Actions("Keep all", () => Add(true), ButtonOf("Skip duplicates", () => Add(false), "outline"))), 515);
    }

    void MoveEntries(Mix mix, RowSelection selected, int from, int to)
    {
        if (to < 0 || to >= mix.Keys.Count || from == to || selected.Contains(to)) return;
        int first = selected.Contains(from) && selected.Count > 1
            ? to + (from < to ? 1 : 0) - selected.Rows.Count(i => i < to) : to;
        Edit(mix, m => m.MoveSelected(selected, from, to), focus: first);
    }

    void RemoveEntries(Mix mix, int[] indices) => Edit(mix, m =>
    {
        foreach (int i in indices.OrderDescending()) m.Keys.RemoveAt(i);
    }, focus: indices.Min());
}
