namespace Opal;

internal partial class Shell
{
    FrameworkElement ProgressView(DiscRip draft, RipProgress initial)
    {
        var picks = draft.Picks;
        var album = draft.Album;
        int total = picks.Length;
        double size = Math.Floor(Math.Clamp(Math.Min(BodyWidth * .325, host.ActualHeight - 365), 240, 460));
        var percent = T("", 21, 500, Accent);
        var position = T("", 21, 500);
        var bar = LeftAligned(Box(null, Accent, 3, 0, 6));
        var folder = T("", 17, 400, Muted);
        ShowFolder(folder, completedRip?.Folder ?? draft.Folder);
        folder.Text = draft.Format + "   ·   " + folder.Text;
        string title = album.Common["Album"], artist = album.Common["Album artist"];
        var actions = size < 310 ? V() : H();
        var stop = ActionButton("Stop ripping", () =>
        {
            if (finalizing || ripping == null) return;
            ripping.Cancel();
            Render();
        });
        if (completedRip is { } result)
        {
            actions.Children.Add(ActionButton("View album", () => Album(result.Song), true));
            actions.Children.Add(size < 310 ? Space(12) : Gap(12));
            actions.Children.Add(Link("Scan another CD", () => ScanDisc()));
        }
        else actions.Children.Add(stop);
        var overview = V(Art(album.Cover, size, 8), Space(21), T(title == "" ? "Audio CD" : title, 36, 700),
            Space(6), T($"{(artist == "" ? "Unknown artist" : artist)}   ·   {total} {(total == 1 ? "track" : "tracks")}   ·   " +
                Len(picks.Select(i => album.Rows[i].Song)), 19, 400, Muted), Space(32), Pair(position, percent),
            Space(13), Box(bar, Line, 3, size, 6), Space(13), folder, Space(21), actions);
        overview.Width = size;
        var complete = T("", 17, 400, Muted);
        var list = V();
        var rows = new List<(Border line, TextBlock name, TextBlock status, Border meter, Border fill, Border check)>();
        int rowHeight = host.ActualHeight < 900 ? 64 : 73;
        foreach (int i in picks)
        {
            var track = album.Rows[i];
            var line = Cols("47", "*", "72", "150");
            var name = T(track["Display title"] != "" ? track["Display title"] :
                track["Title"] != "" ? track["Title"] : $"Track {track.Song.Number:D2}", 18, 500);
            var status = T("Waiting", 17, 400, Muted);
            var check = Glyph(52, Accent);
            Right(status);
            Right(check);
            var fill = LeftAligned(Box(null, Accent, 3, 0, 6));
            var meter = LeftAligned(Box(fill, Line, 3, 85, 6));
            Place(line, Center(T(track.Song.Number.ToString(), 17, 400, Muted)));
            Place(line, Pad(name, 4, 0, 15, 0), 0, 1);
            Place(line, Center(T(Clock(track.Song.Seconds), 17, 400, Muted)), 0, 2);
            Place(line, Pad(meter, 7, 0, 0, 0), 0, 3);
            Place(line, Pad(status, 0, 0, 14, 0), 0, 3);
            Place(line, Pad(check, 0, 0, 14, 0), 0, 3);
            var bg = Box(line, "#00000000", 9, double.NaN, rowHeight - 10);
            rows.Add((bg, name, status, meter, fill, check));
            list.Children.Add(bg);
            list.Children.Add(Space(10));
        }
        var scroll = (ScrollViewer)Scroll(list);
        int previous = -1;
        void Update(RipProgress p)
        {
            bool stopping = ripping?.IsCancellationRequested == true;
            position.Text = stopping ? "Stopping…" : p.Index >= total ? p.Status : $"Track {p.Index + 1} of {total}";
            percent.Text = $"{Math.Floor(p.Overall * 100)}%";
            bar.Width = size * p.Overall;
            stop.IsEnabled = !stopping && p.Index < total;
            if (previous != p.Index)
            {
                complete.Text = p.Index + " complete";
                for (int n = 0; n < rows.Count; n++)
                {
                    var row = rows[n];
                    bool current = n == p.Index;
                    row.line.Background = current ? BrushOf(Selected) : Brushes.Transparent;
                    row.name.Foreground = BrushOf(current ? Accent : Ink);
                    row.status.Foreground = BrushOf(current ? Accent : Muted);
                    row.check.Visibility = n < p.Index ? Visibility.Visible : Visibility.Hidden;
                    row.status.Text = n < p.Index ? "" : "Waiting";
                    row.meter.Visibility = Visibility.Hidden;
                }
                if (p.Index < total)
                    scroll.ScrollToVerticalOffset(Math.Max(0, (p.Index - 3) * rowHeight));
                previous = p.Index;
            }
            if (p.Index >= total) return;
            var active = rows[p.Index];
            active.meter.Visibility = p.Status == "Reading" ? Visibility.Visible : Visibility.Hidden;
            active.fill.Width = 85 * p.Track;
            active.status.Text = p.Status == "Reading" ? $"{Math.Floor(p.Track * 100)}%" : p.Status;
        }
        updateRip = Update;
        Update(initial);
        var table = FillBelow(Pad(Pair(T("Tracks", 28, 700), complete), 16, 8), scroll, 14);
        var body = Cols("a", BodyWidth > 1200 ? "56" : "26", "*");
        Place(body, Scroll(overview));
        Place(body, Card(table, 24), 0, 2);
        var heading = completedRip == null ? DiscHeading(draft, true) : T("Rip complete", 36, 700);
        return FillBelow(heading, body, 28);
    }
}
