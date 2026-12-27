namespace Opal;

internal partial class Shell
{
    partial void DialogChecks(Action<string> capture);
    partial void SettingsChecks(Action<string> capture);
    partial void VisualCheck()
    {
        if (!args.Contains("--capture"))
            return;
        Dispatcher.InvokeAsync(async () =>
        {
            var root = (Grid)Content;
            var log = Path.Combine(Program.Root, "checks.txt");
            try
            {
                File.WriteAllText(log, $"{songs.Count} tracks, {songs.Sum(x => x.Plays)} plays\n");
                var en = Find(songs, "Dramaturgy");
                var jp = Find(songs, "ドラマツルギー");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 50; i++)
                    Find(songs, i % 2 == 0 ? "Eve" : "ドラマツルギー");
                File.AppendAllText(log, $"{Albums(songs).Count()} albums, {VisibleMixes.Count()} playlists, 50 searches in {clock.ElapsedMilliseconds} ms\n");
                clock.Restart();
                for (int i = 0; i < 50; i++)
                    SortSongs(songs, "Most played");
                File.AppendAllText(log, $"Same bilingual match: {en.Intersect(jp).Any()}, 50 sorts in {clock.ElapsedMilliseconds} ms\n");
                DesktopChecks(log);
                statsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (page != "Stats" || listening == null || statsButton.Opacity != 1)
                    throw new InvalidOperationException("Stats navigation failed.");
                var entries = (await listening).Entries;
                if (entries.Sum(e => e.Count) != songs.Sum(s => s.Plays))
                    throw new InvalidOperationException("Listening totals differ from Home.");
                File.AppendAllText(log, $"PASS {entries.Sum(e => e.Count)} listens, {entries.Where(e => e.At != null).Sum(e => e.Count)} dated, {listening.Result.Baseline} baseline\n");
                foreach (int width in new[] { 1920, 1000, 1280 })
                {
                    back.Clear();
                    forward.Clear();
                    page = "Home";
                    detail = query = "";
                    search.Clear();
                    typing.Stop();
                    int height = width == 1920 ? 1080 : 720;
                    Width = width;
                    Height = height;
                    root.Width = width;
                    root.Height = height;
                    UpdateLayout();
                    void Layout()
                    {
                        root.Measure(new Size(width, height));
                        root.Arrange(new Rect(0, 0, width, height));
                        root.UpdateLayout();
                    }
                    Layout();
                    void Capture(string name) => RenderCapture(name, 0);
                    void RenderCapture(string name, int margin)
                    {
                        Layout();
                        double scale = width == 1280 ? 1.5 : 1;
                        var target = new RenderTargetBitmap((int)((width + 2 * margin) * scale), (int)((height + 2 * margin) * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                        var surface = new DrawingVisual();
                        using (var ctx = surface.RenderOpen())
                        {
                            if (margin > 0)
                            {
                                ctx.DrawRectangle(BrushOf("#212225"), null, new Rect(0, 0, width + 2 * margin, height + 2 * margin));
                                ctx.PushTransform(new TranslateTransform(margin, margin));
                            }
                            var rect = new Rect(0, 0, width, height);
                            ctx.DrawRectangle(Background, null, rect);
                            ctx.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = rect }, null, rect);
                            if (margin > 0) ctx.Pop();
                        }
                        target.Render(surface);
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(target));
                        using var file = File.Create(Path.Combine(Program.Root, width + "-" + name + ".png"));
                        png.Save(file);
                    }
                    Navigate("Stats");
                    Capture("Stats");
                    if (entries.FirstOrDefault(x => x.At.HasValue) is { } recorded)
                    {
                        void ClickStats(string tooltip)
                        {
                            var button = Descendants<Button>(host).Single(b => b.ToolTip as string == tooltip);
                            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Layout();
                        }
                        ClickStats("Show history");
                        SetPeriod(ListeningRange.At("Month", recorded.At!.Value));
                        Capture("History");
                        ClickStats("Show albums");
                        ClickStats("Rank by listening time");
                        if (!byTime || statsTab != "Albums") throw new InvalidOperationException("Stats filters failed.");
                        SetPeriod(ListeningRange.Lifetime);
                        Capture("AlbumStats");
                        Navigate("Stats", "Artists/" + recorded.Track.AlbumArtist);
                        Capture("ArtistStats");
                        byTime = false;
                        statsTab = "Tracks";
                    }
                    if (songs.Count == 0)
                    {
                        Navigate("Home");
                        Capture("Empty");
                        Navigate("Settings");
                        Capture("Settings");
                        File.AppendAllText(log, width + " OK\n");
                        continue;
                    }
                    song = songs.FirstOrDefault(x => x.Title == "Chocolate Town") ?? en.FirstOrDefault() ?? songs[0];
                    queue = songs.Where(x => x.Id != song.Id).OrderByDescending(x => x.Plays).DistinctBy(s => s.AlbumKey).Take(8).ToList();
                    foreach (var name in new[] { "Home", "Now", "Queue", "Albums", "Tracks", "Search", "Album", "Artists", "Genres" })
                    {
                        if (name == "Search")
                        {
                            search.Text = en.FirstOrDefault()?.AlbumArtist ?? song.AlbumArtist;
                            typing.Stop();
                            query = search.Text;
                        }
                        Navigate(name, name == "Album" ? (en.FirstOrDefault() ?? song).AlbumKey : name == "Artists" ? (en.FirstOrDefault() ?? song).AlbumArtist : "");
                        Capture(name);
                        if (name == "Home" && width == 1000) RenderCapture("WindowBorder", 24);
                        if (name == "Now" && width == 1000)
                        {
                            var muted = player.IsMuted;
                            player.IsMuted = true;
                            shuffle = true;
                            Render();
                            Capture("ShuffleOn");
                            shuffle = false;
                            repeat = true;
                            Render();
                            Capture("RepeatOn");
                            repeat = false;
                            player.IsMuted = muted;
                        }
                        if (name == "Home" && width == 1000 && queue.Count >= 4)
                        {
                            var sample = new Mix { Name = "On repeat", Recent = DateTime.UtcNow.Ticks, Keys = queue.Select(x => x.Id).ToList() };
                            mixes.Add(sample);
                            try { Render(); Capture("Recents"); }
                            finally { mixes.Remove(sample); }
                        }
                        if (name == "Queue" && width == 1000)
                        {
                            var upcoming = queue;
                            queue = [];
                            Render();
                            Capture("EmptyQueue");
                            queue = upcoming;
                            Render();
                            Layout();
                        }
                        if (name == "Queue" && width == 1000 && queue.Count >= 3)
                        {
                            var list = Descendants<SongList>(host).Single();
                            if (list.Arm(new Point(18, 44), out _))
                            {
                                list.Indicate(new Point(18, 220));
                                Capture("Dragging");
                                list.CancelDrag();
                            }
                        }
                    }
                    if (songs.Count >= 3) PlaylistTransferChecks(log, Capture);
                    if (en.Length > 0)
                    {
                        var rows = AlbumSongs(en[0].AlbumKey);
                        var draft = new AlbumEdit(rows) { Selected = Array.IndexOf(rows, en[0]) };
                        draft.Read();
                        editing = draft;
                        Render();
                        Capture("Editor");
                        Ids(draft);
                        Capture("Ids");
                        Dismiss();
                        ManualSearch(draft);
                        Capture("Manual");
                        Dismiss();
                        var cache = Path.Combine(Program.Root, "MusicBrainz");
                        if (Directory.Exists(cache))
                        {
                            foreach (var path in Directory.EnumerateFiles(cache, "*.json"))
                            {
                                using var json = JsonDocument.Parse(File.ReadAllText(path));
                                if (!json.RootElement.TryGetProperty("media", out _))
                                    continue;
                                var release = MusicBrainz.Parse(json.RootElement);
                                ReleasePicker(draft, [release], release.Artist, release.Title, "");
                                Capture("Releases");
                                Dismiss();
                                draft.Apply(release);
                                draft.Rows[draft.Selected]["Display title"] += " (preview)";
                                if (draft.Changes().Length > 0)
                                {
                                    Review(draft);
                                    Capture("Preview");
                                    Dismiss();
                                }
                                break;
                            }
                        }
                        editing = null;
                        var cd = new AudioDisc("diagnostic", rows.Select((s, n) =>
                            new DiscTrack(n + 1, 0, (int)Math.Round(75 * s.Seconds))).ToArray());
                        rip = new DiscRip("D:", cd, @"C:\Music", "FLAC");
                        rip.Album.Common = draft.Common;
                        rip.Album.Cover = rows[0].Cover;
                        rip.Album.Selected = draft.Selected;
                        for (int j = 0; j < rows.Length; j++)
                        {
                            rip.Album.Rows[j].Fields = draft.Rows[j].Fields;
                            rip.Album.Rows[j]["Display title"] = rows[j].Title;
                        }
                        page = "Rip";
                        Render();
                        Capture("Rip");
                        Button RipControl(string name) => Descendants<Button>(host).Single(b =>
                            System.Windows.Automation.AutomationProperties.GetName(b) == name);
                        void ToggleSelection(string name) => RipControl(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        ToggleSelection("Select or clear all tracks");
                        if (rip.Picks.Length != 0 || RipControl("Start ripping").IsEnabled)
                            throw new InvalidOperationException("Empty CD selection must disable Start ripping.");
                        ToggleSelection("Toggle track 1");
                        if (!rip.Picks.SequenceEqual([0]) || !RipControl("Start ripping").IsEnabled)
                            throw new InvalidOperationException("Single track selection failed.");
                        ToggleSelection("Select or clear all tracks");
                        if (rip.Picks.Length != rows.Length) throw new InvalidOperationException("Select all failed.");
                        File.AppendAllText(log, "PASS CD selection and Start ripping state\n");
                        ripProgress = new(Math.Min(3, rows.Length - 1), .49, .32, "Reading");
                        Render();
                        Capture("Ripping");
                        completedRip = (rows[0], rip.Folder);
                        ripProgress = new(rows.Length, 1, 1, "Rip complete");
                        Render();
                        RipComplete(rip);
                        Capture("RipComplete");
                        Dismiss();
                        completedRip = null;
                        rip = null;
                        ripProgress = null;
                        discMessage = "Connect an optical drive and insert an audio CD.";
                        Render();
                        Capture("NoDrive");
                        page = "Home";
                        Render();
                    }
                    DialogChecks(Capture);
                    SettingsChecks(Capture);
                    if (width == 1920)
                    {
                        var multi = songs.FirstOrDefault(s => s.Disc >= 2);
                        if (multi != null)
                        {
                            Navigate("Album", multi.AlbumKey);
                            Capture("Multidisc");
                        }
                        query = "__No_match__";
                        Navigate("Search");
                        Capture("NoResults");
                    }
                    File.AppendAllText(log, width + " OK\n");
                }
            }
            catch (Exception ex) { File.AppendAllText(log, ex.ToString()); Environment.ExitCode = 1; }
            Close();
        }, DispatcherPriority.ApplicationIdle);
    }
}
