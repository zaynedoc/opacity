using System.Threading;
namespace Opal;

internal partial class Shell
{
    AlbumEdit? editing;
    bool saving, reading;
    readonly MusicBrainz musicBrainz = new(Program.Root);
    CancellationTokenSource? lookup;

    async void EditAlbum(Song[] items)
    {
        if (importing || reading)
        {
            Info("Please wait for the library read to finish.");
            return;
        }
        var draft = new AlbumEdit(items);
        var source = detail;
        reading = true;
        try
        {
            await Task.Run(draft.Read);
            if (closing || importing || page != "Album" || detail != source || overlay != null)
                return;
            editing = draft;
            Render();
        }
        catch (Exception e) { if (!closing) Info(e.Message); }
        finally { reading = false; }
    }
    bool LeaveEditor()
    {
        if (editing == null)
            return true;
        if (saving)
            return false;
        if (editing.Changes().Length > 0 && MessageBox.Show(this, "Discard unsaved metadata changes?", Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;
        editing = null;
        return true;
    }
    static FrameworkElement Labeled(string label, TextBox box, string hint = "")
        => V(T(label, 16, 500, Muted), Space(7), Input(box, hint));
    static FrameworkElement Across(FrameworkElement a, FrameworkElement b)
    {
        var grid = Cols("*", "16", "*");
        Place(grid, a);
        Place(grid, b, 0, 2);
        return grid;
    }
    static TextBox Bound(string value, Action<string> change)
    {
        var box = Field(value);
        box.MaxLength = 500;
        box.TextChanged += (_, _) => change(box.Text.Trim());
        return box;
    }
    FrameworkElement Editor(AlbumEdit album, DiscRip? disc = null)
    {
        var destination = T("", 17, 500);
        void UpdateFolder()
        {
            if (disc != null) ShowFolder(destination, disc.Folder);
        }
        UpdateFolder();
        FrameworkElement Common(string key, string? caption = null) => Labeled(caption ?? key,
            Bound(album.Common[key], v => { album.Common[key] = v; UpdateFolder(); }), "Enter " + key);
        var first = album.Rows[0].Song;
        var top = Pair(disc == null ? T("Edit metadata", 36, 700) : DiscHeading(disc, false), H(T("MusicBrainz", 18, 400, Muted), Gap(14),
            ActionButton("Auto search", () => AutoSearch(album)), Gap(22),
            Btn(Pad(T("Search manually", 17, 500), 8, 0), () => ManualSearch(album), "Search MusicBrainz", 44)));
        var cover = Cols("150", "*");
        Place(cover, Btn(Art(album.Cover != "" ? album.Cover : first.Cover, 136, 7), () => ArtworkMenu(album), "Album artwork", 136, 136));
        Place(cover, V(Common("Album", "Album title"), Space(13), Common("Album artist")), 0, 1);
        var left = V(Pair(T("Album", 28, 700), Link("MusicBrainz IDs", () => Ids(album))), Space(22), cover, Space(20),
            Across(Common("Date"), Common("Genre")), Space(18), Common("Label", "Label name"), Space(18),
            Across(Common("Catalog number"), Common("Country")), Space(18), Common("Barcode"), Space(18), Common("ASIN"));
        left.Children.Add(Space(14));
        left.Children.Add(LeftAligned(Link("Choose artwork", () => ArtworkMenu(album))));
        if (album.Cover != "")
            left.Children.Add(Link("Remove staged artwork", () => { album.Cover = ""; Render(); }));
        var foot = new Grid();
        Grid LineGrid() => Cols(disc == null ? "60" : "96", "1.25*", "1.25*", "*", "76");
        var headers = LineGrid();
        headers.Height = 43;
        string[] names = ["No.", "Title", "Display title", "Artist", "Length"];
        for (int i = 1; i < 5; i++)
            Place(headers, Pad(T(names[i], 16, 500, Muted), 9, 0), 0, i);
        var count = T(album.Rows.Length + " tracks", 17, 400, Muted);
        var start = disc == null ? null : ActionButton("Start ripping", () => StartRip(disc), true);
        var ticks = new List<Border>();
        void UpdateSelection()
        {
            if (disc == null) return;
            int n = disc.Picks.Length;
            count.Text = n + " selected";
            start!.IsEnabled = n > 0 && !importing;
            for (int i = 0; i < ticks.Count; i++)
            {
                bool on = i == 0 ? n == disc.Selected.Length : disc.Selected[i - 1];
                bool mixed = i == 0 && n > 0 && !on;
                var tick = ticks[i];
                tick.Background = tick.BorderBrush = BrushOf(on || mixed ? Accent : Line);
                tick.Child = on ? Glyph(48, Bg) : mixed ? Box(null, Bg, 1, 10, 2) : null;
                if (!on && !mixed) tick.BorderBrush = BrushOf(Muted);
            }
        }
        UIElement Label(TextBlock text, int index)
        {
            if (disc == null) return Center(text);
            var tick = Box(null, Line, 5, 20, 20);
            tick.BorderThickness = new Thickness(1);
            ticks.Add(tick);
            var button = Btn(tick, () =>
            {
                if (index < 0) Array.Fill(disc.Selected, !disc.Selected.All(x => x));
                else disc.Selected[index] = !disc.Selected[index];
                UpdateSelection();
            }, index < 0 ? "Select or clear all tracks" : "Toggle track " + (index + 1), 43, 44);
            var line = Cols("44", "*");
            Place(line, button);
            Place(line, Center(text), 0, 1);
            return line;
        }
        Place(headers, Label(T(names[0], 16, 500, Muted), -1));
        var selected = new List<(Border background, TextBox field)>();
        void Select(int index)
        {
            album.Selected = index;
            var row = album.Rows[index];
            foreach (var (background, field) in selected)
            {
                background.Background = (int)background.Tag == index ? BrushOf(Selected) : Brushes.Transparent;
                field.Foreground = BrushOf((int)background.Tag == index ? Accent : Muted);
            }
            var line = Cols("67", "172", "14", "*");
            Place(line, V(T("Track", 16, 500, Muted), Space(13), T((index + 1).ToString("D2"), 21, 500)));
            Place(line, Labeled("ISRC", Bound(row["ISRC"], v => row["ISRC"] = v)), 0, 1);
            Place(line, Labeled("MusicBrainz recording ID", Bound(row["Recording ID"], v => row["Recording ID"] = v)), 0, 3);
            foot.Children.Clear();
            Place(foot, line);
        }
        var rows = V();
        for (int i = 0; i < album.Rows.Length; i++)
        {
            int index = i;
            var edit = album.Rows[i];
            var grid = LineGrid();
            grid.Height = disc != null && host.ActualHeight < 900 ? 46 : 50;
            var bg = Box(grid, "#00000000", 8);
            bg.Tag = index;
            var number = T(edit.Song.Number == 0 ? (i + 1).ToString() : edit.Song.Number.ToString(), 16, 400, Muted);
            Place(grid, Label(number, index));
            string[] keys = ["Title", "Display title", "Artist"];
            for (int j = 0; j < keys.Length; j++)
            {
                var key = keys[j];
                var box = Bound(edit[key], v => edit[key] = v);
                box.FontSize = 17;
                box.Padding = new Thickness(6, 1, 6, 1);
                box.Height = 38;
                box.Margin = new Thickness(3, 0, 3, 0);
                box.BorderThickness = new Thickness(1);
                box.BorderBrush = Brushes.Transparent;
                box.ToolTip = key + " · Disc " + edit.Song.Disc + " · " + (disc == null ? Path.GetFileName(edit.Song.Path) : $"Track {i + 1}");
                box.GotKeyboardFocus += (_, _) => { Select(index); box.BorderBrush = BrushOf(Accent); box.Background = BrushOf(InputBg); };
                box.LostKeyboardFocus += (_, _) => { box.BorderBrush = Brushes.Transparent; box.Background = Brushes.Transparent; };
                if (j == 1)
                    selected.Add((bg, box));
                Place(grid, box, 0, j + 1);
            }
            Place(grid, Center(T(edit.Error == "" ? Clock(edit.Song.Seconds) : "Offline", 17)), 0, 4);
            bg.PreviewMouseLeftButtonDown += (_, _) => Select(index);
            rows.Children.Add(bg);
        }
        Select(album.Selected);
        UpdateSelection();
        var table = Rows("a", "*", "a");
        Place(table, V(Pair(H(T("Tracks", 28, 700), Gap(16), count), T(disc != null && album.Notice != "" ? album.Notice : "Display titles are local only.", 16, 400, Muted)), Space(15), headers, Rule()));
        Place(table, Scroll(rows), 1);
        Place(table, V(Rule(), Space(15), foot), 2);
        var body = Cols(BodyWidth < 1160 ? "368" : "414", "26", "*");
        if (disc != null) left.Margin = new Thickness(0, 0, 12, 0);
        Place(body, Card(Scroll(left), 24));
        Place(body, Card(table, 24), 0, 2);
        var view = Rows("a", "*", "a");
        Place(view, Pad(top, 0, 0, 0, 25));
        Place(view, body, 1);
        if (disc != null)
        {
            Place(view, Pad(RipFooter(disc, destination, start!), 0, 24, 0, 0), 2);
            return view;
        }
        Place(view, Pad(Pair(T(saving ? "Saving and verifying files…" : album.Notice, 17, 400, Muted),
            H(ActionButton("Cancel", () => { if (LeaveEditor()) Render(); }), Gap(14),
            ActionButton("Save changes", () => Review(album), true))), 0, 24, 0, 0), 2);
        view.IsEnabled = !saving;
        return view;
    }
    void ArtworkMenu(AlbumEdit album) => Menu(("Choose local cover…", () =>
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Cover image|*.jpg;*.jpeg;*.png" };
        if (pick.ShowDialog(this) != true)
            return;
        try
        {
            if (Art(pick.FileName, 136).Child != null)
                throw new InvalidDataException("The image could not be read.");
            var dir = Directory.CreateDirectory(Path.Combine(Program.Root, "Art")).FullName;
            var dest = Path.Combine(dir, Guid.NewGuid() + Path.GetExtension(pick.FileName));
            File.Copy(pick.FileName, dest);
            album.Cover = dest;
            Render();
        }
        catch (Exception e) { Info(e.Message); }
    }
    ), ("Get MusicBrainz front cover", () => FetchCover(album)), ("Keep current artwork", () => { album.Cover = ""; Render(); }
    ));
    void Review(AlbumEdit album)
    {
        var changes = album.Changes();
        if (changes.Length == 0)
        {
            Info("No metadata changes to save.");
            return;
        }
        int files = changes.Count(c => c.FileEdit);
        var rows = V();
        foreach (var edit in changes)
        {
            rows.Children.Add(Pad(T(Path.GetFileName(edit.Track.Song.Path), 18, 600), 0, 12));
            foreach (var (key, value) in edit.Changes)
            {
                string before = edit.Track.Original.GetValueOrDefault(key, "");
                var text = T(key == "Artwork" ? "Replace front cover" : $"{key}   ·   {before}  →  {value}", 17, 400, Muted);
                text.TextWrapping = TextWrapping.Wrap;
                rows.Children.Add(Pad(text, 0, 3, 12, 3));
            }
            rows.Children.Add(Space(10));
            rows.Children.Add(Rule());
        }
        var scroll = Scroll(rows);
        scroll.Height = Math.Min(382, frame.ActualHeight - 300);
        Dialog("Review changes", V(T($"{files} files will be backed up and updated. Display titles stay in Opacity.", 17, 400, Muted),
            Space(16), scroll, Space(20), Right(H(ActionButton("Cancel", Dismiss), Gap(12),
            ActionButton("Save changes", () => Commit(album, changes), true)))), 850);
    }
    async void Commit(AlbumEdit album, TagChange[] changes)
    {
        if (saving)
            return;
        if (active != null && changes.Any(c => c.FileEdit && c.Track.Song.Id == song?.Id))
        {
            Info("Switch to a different track before saving the playing file.");
            return;
        }
        Dismiss();
        saving = true;
        header.IsEnabled = false;
        Render();
        try
        {
            await Task.Run(() => Tags.Save(db, changes));
            editing = null;
            images.Clear();
            LoadLibrary();
            detail = songs.First(s => s.Id == album.Rows[0].Song.Id).AlbumKey;
            if (assets.ApplicationId != "")
            {
                // A Discord preference failure must never turn a successful tag save into a failed save.
                try
                {
                    var ids = album.Rows.Select(r => r.Song.Id).ToHashSet();
                    var next = assets.AfterEdit(album.Rows.Select(r => r.Song), songs.Where(s => ids.Contains(s.Id)));
                    if (next != assets)
                    {
                        db.Put("discord", next);
                        assets = next;
                    }
                }
                catch (Exception) { Info("Metadata saved. Check the Discord artwork mapping in Settings."); }
            }
        }
        catch (Exception e) { Info("Could not complete the save. " + e.Message); }
        finally { saving = false; header.IsEnabled = true; Render(); }
    }
}
