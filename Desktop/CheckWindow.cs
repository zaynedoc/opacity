using Avalonia.VisualTree;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    async Task CheckWindow(string output)
    {
        try
        {
            await Task.Delay(250);
            Diagnostics.Check(songs.Length == 0 && player.Current == null, "fresh preview profile");
            Width = 1000;
            Height = 720;
            await Task.Delay(140);
            Render("Dark-1000-Empty", 1000, 720, 1);
            await Task.Run(() => Diagnostics.Seed(Program.Root, false));
            await Reload();
            var face = new Typeface(FontFamily).GlyphTypeface;
            Diagnostics.Check(face.FamilyName == "Opal Sans", "Opal Sans loaded");
            Diagnostics.Check(songs.Length == 5000 && songs.Count(s => !s.Missing) == 100, "5000 tracks, 100 online");
            var tracks = songs.Where(s => !s.Missing).OrderBy(s => s.Path).ToArray();
            player.SetVolume(0);
            // Do not hold a paused audio device through a long offscreen render sweep.
            // The last check here and the separate decoder diagnostic exercise playback.
            player.Select(tracks[0]);
            foreach (var track in tracks.Skip(1)) player.Add(track, false);
            Refresh();
            Go("Tracks");
            await Task.Delay(180);
            int realized = activeRows!.GetVisualDescendants().OfType<ListBoxItem>().Count();
            Diagnostics.Check(realized is > 0 and < 80, $"track list virtualization ({realized} realized)");
            SearchBox.Text = "Track 0037";
            await Task.Delay(140);
            Diagnostics.Check(page.Name == "Search" && activeRows?.ItemCount == 1, "search by track");
            SearchBox.Text = "";
            await Task.Delay(140);
            Diagnostics.Check(page.Name == "Tracks" && activeRows?.ItemCount == 5000, "search reset");
            await CheckBrowse(output, tracks);
            int renders = 1;
            foreach (string mode in new[] { "Dark", "Light" })
            {
                SetTheme(mode);
                foreach (int width in new[] { 1000, 1280, 1920 })
                {
                    int height = width == 1920 ? 1080 : 720;
                    Width = width;
                    Height = height;
                    await Task.Delay(90);
                    double scale = width == 1280 ? 1.5 : 1;
                    async Task Snap(string name)
                    {
                        if (page.Name == "History") await statisticsReady;
                        await Task.Delay(90);
                        Render($"{mode}-{width}-{name}", width, height, scale);
                        renders++;
                        if (Overlay.IsVisible) Dismiss();
                    }
                    foreach (string name in new[] { "Home", "Tracks", "Albums", "Artists", "Genres", "Search", "Now", "Queue" })
                    {
                        Go(name, name == "Search" ? "Event 0" : "");
                        await Snap(name);
                    }
                    Go("Album", tracks[0].AlbumKey);
                    await Snap("Album");
                    ToggleRow(trackChoices!, 0, false);
                    ToggleRow(trackChoices!, 2, false);
                    await Snap("TrackSelection");
                    var batch = SelectedBatch(trackChoices!, 0);
                    ChooseTargets(batch);
                    await Snap("PlaylistTargets");
                    Go("Playlists", "Sample");
                    await Snap("Playlists");
                    SaveList([]);
                    await Snap("New");
                    Rename(activeMix!);
                    await Snap("Rename");
                    PickSongs(activeMix!);
                    await Snap("Pick");
                    CopyTo(batch, [activeMix!]);
                    await Snap("Duplicates");
                    Go("Tracks");
                    await Task.Delay(90);
                    BeginDrag(batch);
                    dwell.Stop();
                    var target = PageArea.GetVisualDescendants().OfType<Button>()
                        .Single(c => c.Tag is Site { Label: "Playlists" });
                    var pt = target.TranslatePoint(new Point(5, 5), Frame)!.Value;
                    TrackDrag(pt, 0);
                    TrackDrag(pt, 999);
                    Diagnostics.Check(page.Name == "Tracks" && DwellMark.IsVisible, "still dragging at 999 ms");
                    await Snap("Dragging");
                    TrackDrag(pt, 1000);
                    Diagnostics.Check(page.Name == "Playlists", "opened Playlists at 1000 ms");
                    await Snap("PlaylistHover");
                    EndDrag();
                    statsTab = "Tracks";
                    byTime = false;
                    period = ListeningRange.Lifetime;
                    Go("History");
                    await Snap("Stats");
                    CustomDates();
                    await Snap("CustomDates");
                    statsTab = "History";
                    ShowPage();
                    await Snap("History");
                    Go("History", "Artists/" + tracks[0].AlbumArtist);
                    await Snap("ArtistStats");
                    Go("History", "Albums/" + tracks[0].AlbumKey);
                    await Snap("AlbumStats");
                    Go("History", "Tracks/" + tracks[0].Id);
                    await Snap("TrackStats");
                    Go("Settings");
                    await Snap("Settings");
                    EditHome();
                    await Snap("HomeLayout");
                    ExportDialog();
                    await Snap("Export");
                    RecentSearches();
                    await Snap("RecentSearches");
                    Shortcuts();
                    await Snap("Shortcuts");
                    MissingDialog(songs.Where(t => t.Missing).Take(3).ToArray());
                    await Snap("Missing");
                }
            }
            void Render(string name, int width, int height, double scale)
            {
                var surface = (Control)Content!;
                surface.Measure(new Size(width, height));
                surface.Arrange(new Rect(0, 0, width, height));
                using var picture = new RenderTargetBitmap(new PixelSize((int)(width * scale), (int)(height * scale)),
                    new Vector(96 * scale, 96 * scale));
                picture.Render(surface);
                picture.Save(Path.Combine(output, name + ".png"), PngBitmapEncoderOptions.Default);
            }
            Width = 850;
            Height = 540;
            await Task.Delay(125);
            foreach (var item in new[] { "History", "Playlists", "Album", "Settings" })
            {
                statsTab = "Tracks";
                Go(item, item == "Album" ? tracks[0].AlbumKey : "");
                await statisticsReady;
                await Task.Delay(120);
                Render("Light-850-" + (item == "History" ? "Stats" : item), 850, 540, 1);
                renders++;
            }
            Diagnostics.Check(renders >= 170 && Directory.GetFiles(output, "*.png").Length == renders, $"{renders} renders");
            player.Stop();
            var audio = Directory.CreateDirectory(Path.Combine(output, "added")).FullName;
            var file = Path.Combine(audio, "new.wav");
            SilentFixture.WriteSilence(file, 3);
            await Reload(audio);
            await Reload(audio);
            Diagnostics.Check(songs.Length == 5001 && db.Get("previewFolders", Array.Empty<string>()).SequenceEqual([audio]),
                "folder import and repeat scan through the shell");
            var added = songs.Single(s => s.Path == file);
            Go("Queue");
            StartTracks([added, tracks[1], tracks[1], tracks[2]], 0);
            pressed = new Site("", Index: 2, QueueVersion: player.Revision);
            BeginDrag(new([tracks[2]], []));
            Drop(new Site("", Index: 1, QueueVersion: player.Revision));
            Run(() => player.Move(0, 0));
            Diagnostics.Check(player.Upcoming.SequenceEqual([tracks[2], tracks[1]]), "reorder and remove queued occurrences");
            for (int i = 0; i < 60 && player.Position < .15 && player.Completions == 0; i++) await Task.Delay(100);
            Diagnostics.Check(failure == null && player.Playing && (player.Position > 0 || player.Completions > 0), "playback advances before close");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Program.Result = 1;
        }
        finally { Close(); }
    }
}
