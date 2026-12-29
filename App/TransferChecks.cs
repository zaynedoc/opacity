namespace Opal;

internal partial class Shell
{
    // Run on the disposable --capture profile. Exercise routing and view replacement
    // with frame-relative points and a controlled clock, without moving the OS pointer.
    void PlaylistTransferChecks(string log, Action<string> capture)
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        Point At(FrameworkElement element) =>
            element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), frame);
        Button FindButton(string name) => Descendants<Button>(overlay ?? (DependencyObject)frame)
            .First(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
        void Click(Button b)
        {
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            UpdateLayout();
        }
        void Grab(FrameworkElement element)
        {
            ArmTransfer(At(element), ModifierKeys.None);
            var take = dragStart?.Site.Take ?? throw new InvalidOperationException("Drag source not hit.");
            dragStart = null;
            ShowTransfer(take());
            UpdateLayout();
        }
        long now = 0;
        void Hold(string label, string destination)
        {
            var point = At(FindButton(label));
            string prior = page;
            TrackTransfer(point, timestamp: now);
            TrackTransfer(point, timestamp: now + 999);
            Require(page == prior, "Navigation started before one second.");
            if (label == "Playlists") capture("PlaylistHover");
            TrackTransfer(point, timestamp: now + 1000);
            now += 1100;
            UpdateLayout();
            Require(page == destination && carrying != null,
                $"Lost transfer hovering over {label} (page {page}, carrying {carrying != null}, target {overSite?.Label}).");
        }
        var saved = mixes;
        Mix Sample(string name) => new() { Name = ValidName(name) ? name : Guid.NewGuid().ToString() };
        var source = Sample("Road trip");
        var other = Sample("On repeat");
        var target = Sample("Favorites");
        var extra = Sample("Weekend");
        mixes = [source, other, target, extra, .. saved];
        try
        {
            var album = songs.GroupBy(s => s.AlbumKey).FirstOrDefault(g => g.Count() >= 3);
            if (album == null) Navigate("Tracks");
            else Navigate("Album", album.Key);
            UpdateLayout();
            var lines = Descendants<TrackLine>(host).Take(3).ToArray();
            Click(Descendants<PickButton>(lines[2]).Single());
            Click(Descendants<PickButton>(lines[0]).Single());
            capture("TrackSelection");
            Grab(lines[0]);
            var expected = carrying!.Tracks.Select(s => s.Id).ToArray();
            Require(expected.Length == 2 && selection!.Selected.Rows.SequenceEqual([0, 2]), "Lost checked rows.");
            Hold("Library", "Albums");
            Hold("Playlists", "Playlists");
            Hold(other.Name, "Playlists");
            Require(CurrentMix == other && other.Keys.Count == 0, "Hover changed playlist content.");
            DropTransfer(At(FindButton(other.Name)));
            UpdateLayout();
            Require(other.Keys.SequenceEqual(expected), "Drop did not preserve selected track order.");
            Grab(FindButton(other.Name));
            DropTransfer(At(FindButton(other.Name)));
            Require(overlay == null && other.Keys.Count == 2, "Self-drop duplicated tracks.");
            Grab(FindButton(other.Name));
            DropTransfer(At(FindButton(source.Name)));
            UpdateLayout();
            Require(source.Keys.SequenceEqual(expected) && other.Keys.SequenceEqual(expected), "Playlist copy changed source.");
            Grab(FindButton(other.Name));
            DropTransfer(At(FindButton(source.Name)));
            UpdateLayout();
            Click(FindButton("Skip duplicates"));
            Require(source.Keys.SequenceEqual(expected), "Skipping duplicates changed order.");
            Grab(FindButton(source.Name));
            EndTransfer();
            DropTransfer(At(FindButton(target.Name)));
            Require(target.Keys.Count == 0, "Cancelled transfer still added tracks.");
            Click(FindButton("Select " + source.Name));
            Click(FindButton("Select " + other.Name));
            Click(FindButton("Add to playlist"));
            Click(FindButton(target.Name));
            Click(FindButton(extra.Name));
            capture("PlaylistTargets");
            Click(FindButton("Add to 2 playlists"));
            Click(FindButton("Keep all"));
            Require(target.Keys.SequenceEqual(expected.Concat(expected)) &&
                Mix.Read(db).Single(m => m.Name == extra.Name).Keys.SequenceEqual(target.Keys), "Batch copy did not persist.");
            File.AppendAllText(log, "PASS track selection, delayed navigation, playlist copy and multiple destinations\n");
        }
        finally
        {
            EndTransfer();
            Dismiss();
            if (copyResult != null) frame.Children.Remove(copyResult);
            mixes = saved;
            db.Put("mixes", saved);
            Navigate("Home");
        }
    }
}
