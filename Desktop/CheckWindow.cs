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
            player.Play(tracks);
            player.Toggle();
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
                    foreach (string name in new[] { "Home", "Tracks", "Albums", "Album", "Playlists", "Search", "Now", "Queue", "History", "Settings" })
                    {
                        Go(name, name == "Album" ? tracks[0].AlbumKey : name == "Search" ? "Track 003" : "");
                        await Task.Delay(115);
                        Render($"{mode}-{width}-{name}", width, height, scale);
                    }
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
            Diagnostics.Check(Directory.GetFiles(output, "*.png").Length == 61, "61 renders");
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
            Run(() => player.Move(2, -1));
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
