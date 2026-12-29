using System.Text;
namespace Opal;

internal static class Csv
{
    static string Quote(string value)
    {
        var text = value.TrimStart();
        if (text.Length > 0 && "=+-@".Contains(text[0]))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
    public static void Export(string path, IEnumerable<Song> tracks)
    {
        var temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temp, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("Display title,Original title,Artist,Album,Album artist,Genre,Year,Disc,Track,Duration (s),Imported plays,Opacity plays,Lifetime plays,MusicBrainz release,Available");
                foreach (var s in tracks)
                {
                    var values = new[]{s.Title,s.Original,s.Artist,s.Album,s.AlbumArtist,s.Genre,s.Year,s.Disc.ToString(),s.Number.ToString(),
                        s.Seconds.ToString("0.###",CultureInfo.InvariantCulture),s.Imported.ToString(),s.Local.ToString(),s.Plays.ToString(),s.Release,s.Missing?"No":"Yes"};
                    writer.WriteLine(string.Join(",", values.Select(Quote)));
                }
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
internal partial class Shell
{
    string archive = "", summary = "";
    bool importing;
    TextBlock? statusLabel;
    static Border Setting(string text, FrameworkElement action, string help = "", double height = 80)
    {
        FrameworkElement title = T(text, 20, 500);
        if (help != "")
        {
            var note = T(help, 17, 400, Muted);
            note.ToolTip = help;
            title = V(title, Space(5), note);
            title.VerticalAlignment = VerticalAlignment.Center;
        }
        var row = Pair(Pad(title, 0, 0, 18, 0), action);
        var item = Pad(row, 0, 0);
        item.Height = height;
        return item;
    }
    static FrameworkElement Group(params FrameworkElement[] entries)
    {
        var panel = V();
        foreach (var entry in entries)
        {
            if (panel.Children.Count > 0)
                panel.Children.Add(Rule());
            panel.Children.Add(entry);
        }
        return Card(Pad(panel, 30, 0), 0);
    }
    static FrameworkElement Heading(string label) => Pad(T(label, 24, 650), 0, 30, 0, 14);
    Button Switch(string label, bool on, Action action)
    {
        var thumb = Box(null, on ? Bg : "SwitchThumb", 10, 20, 20);
        thumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var track = Box(Pad(thumb, 4, 0), on ? Accent : "SwitchOff", 14, 50, 28);
        var toggle = Btn(track, action, label, 46, 50);
        System.Windows.Automation.AutomationProperties.SetItemStatus(toggle, on ? "On" : "Off");
        return toggle;
    }
    partial void SettingsView(ref FrameworkElement? view)
    {
        if (page != "Settings")
            return;
        var share = Switch("Share playback on Discord", sharing, () =>
        {
            if (!sharing && assets.ApplicationId == "")
            {
                DiscordDialog();
                return;
            }
            sharing = !sharing;
            db.Put("share", sharing);
            if (!sharing)
                presence.Dispose();
            Render();
        });
        var settings = Group(Setting("Show what I’m playing on Discord", share),
            Setting("Discord application ID", ActionButton("Set application ID", DiscordDialog)),
            Setting("Album artwork", ActionButton("Manage artwork", () => DiscordArtwork())));
        var data = Group(Setting("Export data", ActionButton("Export CSV", ExportDialog), "Save track details, album tags and play counts to a CSV file.", 94));
        statusLabel = T(summary, 16, 400, Muted);
        statusLabel.TextWrapping = TextWrapping.Wrap;
        var refresh = ActionButton(importing ? "Refreshing…" : "Refresh now", () => RefreshLibrary(archive, true, ""), true);
        refresh.IsEnabled = !importing;
        var sources = V(Heading("Library sources"), Group(
            Setting("Windows Media Player Legacy", refresh, archive == "" ? "Read current tracks, playlists and play counts." : "Refresh WMPL and Wrap history on demand.", 94),
            Setting("WMPL Wrap history", H(ActionButton("Choose folder", ChooseArchive), Gap(10), ActionButton("Import history", () => { if (archive == "") ChooseArchive(); else RefreshLibrary(archive, false, ""); })), archive == "" ? "Select the data folder containing snapshots." : archive, 94),
            Setting("Local music", ActionButton("Add folder", ChooseMusic), "Add new tracks or rescan a folder after moving files.", 94),
            Setting("Relocated tracks", ActionButton("Review matches", ReviewLinks), "Undo or restore track matches.", 94)),
            Space(14), statusLabel, Space(10), T($"{songs.Count:N0} tracks   ·   {songs.Sum(x => x.Plays):N0} lifetime plays", 17, 400, Muted), Space(30));
        var stack = V(T("Settings", 38, 700));
        if (songs.Count == 0)
            stack.Children.Add(sources);
        stack.Children.Add(V(Heading("Appearance"), Group(
            Setting("Theme", ThemeControl()),
            Setting("Home layout", ActionButton("Edit layout", EditHome),
                string.Join("   ·   ", homeLayout.Visible.Select(HomeLayout.Title)), 90),
            Setting("Interface size", ScaleControls(), "Use Ctrl + or Ctrl − to zoom. Ctrl 0 resets to 75%.", 90),
            Setting("Scroll speed", ScrollSpeedControls(), $"100% uses Windows wheel speed. Reset returns to {DefaultScrollSpeed}%.", 90)),
            Heading("Discord Rich Presence"), settings, Heading("Library data"), data));
        if (songs.Count > 0)
            stack.Children.Add(sources);
        view = Scroll(stack);
    }
    void DiscordDialog() => Prompt("Discord application ID", "Application ID", Diagnostic ? "" : assets.ApplicationId, "Enter the numeric ID from Discord", "Save", text =>
    {
        presence.Dispose();
        assets = assets.ForApplication(db, text);
        db.Put("discord", assets);
        LoadAssets();
        Share();
        Render();
    }, text => ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0);
    void ExportDialog() => Prompt("Export CSV", "File name", "Music library.csv", "Music library.csv", "Save as…", name =>
    {
        var picker = new Microsoft.Win32.SaveFileDialog { FileName = name, Filter = "CSV files|*.csv", DefaultExt = ".csv", AddExtension = true };
        if (picker.ShowDialog(this) != true)
            return;
        if (!picker.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            Info("Choose a .csv file.");
            return;
        }
        try
        {
            Csv.Export(picker.FileName, songs);
            Info($"Exported {songs.Count:N0} tracks.");
        }
        catch (Exception e) { Info("Could not save CSV. " + e.Message); }
    }, name => name.Length > 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    void ChooseMusic()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a music folder" };
        if (dlg.ShowDialog(this) == true)
            RefreshLibrary("", false, dlg.FolderName);
    }
    void ChooseArchive()
    {
        if (importing)
            return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the WMPL Wrap data folder" };
        if (dlg.ShowDialog(this) != true)
            return;
        var path = dlg.FolderName;
        if (Path.GetFileName(path).Equals("snapshots", StringComparison.OrdinalIgnoreCase))
            path = Path.GetDirectoryName(path) ?? path;
        if (!Directory.Exists(Path.Combine(path, "snapshots")))
        {
            Info("Select a folder containing snapshots.");
            return;
        }
        archive = path;
        db.Put("archive", path);
        LoadAssets();
        Render();
    }
    async void RefreshLibrary(string history, bool live, string folder)
    {
        if (importing)
            return;
        importing = true;
        if (statusLabel != null)
            statusLabel.BringIntoView();
        void Status(string text)
        {
            summary = text;
            if (statusLabel != null)
                statusLabel.Text = text;
        }
        Status("Preparing import…");
        try
        {
            var result = await Task.Run(() => db.Import(history, live, folder, text => Dispatch(() => Status(text))));
            db.Put("lastImport", result);
            LoadLibrary();
            Status(result);
        }
        catch (Exception e) { Status("Refresh failed. " + e.Message); }
        finally { importing = false; Render(); }
        if (IsVisible)
            Info(summary);
    }
    void ReviewLinks()
    {
        if (importing)
            return;
        var links = db.Links();
        var files = db.Get("paths", new Dictionary<string, string>());
        if (links.Count == 0)
        {
            Info("No track matches yet.");
            return;
        }
        var filter = Field("");
        var panel = new Grid { Height = 365 };
        void ShowMatches()
        {
            var rows = links.Select(x => (x.Old, x.Accepted, from: files.GetValueOrDefault(x.Old, x.Old), to: files.GetValueOrDefault(x.New, x.New)))
                .Where(x => (x.from + " " + x.to).Contains(filter.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
            panel.Children.Clear();
            Place(panel, new SongList(rows.Length, i =>
            {
                var link = rows[i];
                var undo = ActionButton(link.Accepted ? "Undo" : "Restore", () =>
                {
                    db.Link(link.Old, !link.Accepted);
                    LoadLibrary();
                    Render();
                    links = db.Links();
                    ShowMatches();
                });
                var names = V(T(link.from, 15, 400, Muted), Space(5), T(link.to, 16));
                names.ToolTip = link.from + "\n" + link.to;
                return Pad(Pair(Pad(names, 0, 0, 15, 0), undo), 0, 9, 10, 9);
            }));
        }
        filter.TextChanged += (_, _) => ShowMatches();
        ShowMatches();
        Dialog("Relocated tracks", V(Input(filter, "Filter by folder or file", true), Space(18), panel), 840, filter);
    }
    partial void SettingsChecks(Action<string> capture)
    {
        Navigate("Settings");
        capture("Settings");
        EditHome();
        capture("HomeLayout");
        Dismiss();
        DiscordDialog();
        capture("Discord");
        Dismiss();
        DiscordArtwork();
        capture("ArtworkMappings");
        Dismiss();
        if (song != null)
        {
            var original = assets;
            var example = new Song { Album = song.Album, AlbumArtist = song.AlbumArtist, Cover = song.Cover,
                Release = "11111111-2222-3333-4444-555555555555" };
            var mapping = Mapping.For(example);
            try
            {
                // Use an in-memory example to exercise an inherited rule without sending presence.
                assets = new AssetsConfig("", [mapping with { ReleaseId = "", AssetKey = "example_cover" }]);
                var inherited = assets;
                EditDiscordArtwork(mapping, example);
                capture("ArtworkRelease");
                void Click(string name) => Descendants<Button>(overlay!).Single(b =>
                    System.Windows.Automation.AutomationProperties.GetName(b) == name)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click("Use default");
                if (Descendants<TextBox>(overlay!).Single().Text != AssetsConfig.DefaultKey)
                    throw new InvalidOperationException("Default artwork was not staged.");
                Click("Cancel");
                if (overlay != null || assets != inherited)
                    throw new InvalidOperationException("Cancel changed the artwork mapping.");
            }
            finally { assets = original; }
        }
        ExportDialog();
        capture("Export");
        Dismiss();
        Csv.Export(Path.Combine(Program.Root, "check.csv"), songs);
        File.AppendAllText(Path.Combine(Program.Root, "checks.txt"), $"{assets.AllMappings.Count()} mappings, {assets.AllMappings.Select(x => x.AssetKey).Distinct().Count()} asset keys, ID configured {assets.ApplicationId.Length > 0}\n");
    }
}
