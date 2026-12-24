namespace Opal;

internal partial class Shell
{
    FrameworkElement Activity(ListenEntry[] current, bool compact)
    {
        var dated = current.Where(e => e.At.HasValue).ToArray();
        Button Metric(string name, bool time)
        {
            var button = Btn(Pad(T(name, 16, 500, time == byTime ? Ink : Muted), 14, 0),
                () => { byTime = time; Render(); }, "Rank by " + name.ToLowerInvariant(), 34, surface: true);
            if (time == byTime) button.Background = BrushOf("#3B4251");
            return button;
        }
        var toggle = Box(Pad(H(Metric("Listens", false), Metric("Listening time", true)), 3, 3), "#17191D", 9);
        FrameworkElement Panel(UIElement chart, string caption) =>
            Card(FillBelow(Pair(H(T("Activity", 24, 650), Gap(16), T(caption, 16, 400, Muted)), toggle), chart, 12), compact ? 14 : 20);
        if (dated.Length == 0)
            return Panel(Center(T("No dated listens in this period", 18, 400, Muted)), "");

        var first = period == ListeningRange.Lifetime ? dated.Min(x => x.At!.Value).Date : period.From;
        var end = period == ListeningRange.Lifetime ? dated.Max(x => x.At!.Value).Date.AddDays(1) : period.Until;
        int days = (end - first).Days;
        bool hourly = days == 1, monthly = days > 210 || period.Mode == "Year";
        int step = days <= 31 ? 1 : 7;
        if (monthly) first = new DateTime(first.Year, first.Month, 1);
        int months = (end.Year - first.Year) * 12 + end.Month - first.Month + (end.Day > 1 ? 1 : 0);
        int stride = Math.Max(1, (months + 29) / 30);
        int count = hourly ? 24 : monthly ? (months + stride - 1) / stride : (days + step - 1) / step;
        var values = new double[count];
        foreach (var e in dated)
        {
            var at = e.At!.Value;
            int index = hourly ? at.Hour : monthly ? ((at.Year - first.Year) * 12 + at.Month - first.Month) / stride
                : (at.Date - first).Days / step;
            values[index] += byTime ? e.Seconds : e.Count;
        }
        double peak = values.Max();
        var plot = Rows("*", "26");
        var bars = Cols(Enumerable.Repeat("*", count).ToArray());
        Place(plot, bars);
        int height = compact ? 68 : 96;
        for (int i = 0; i < count; i++)
        {
            var start = hourly ? first.AddHours(i) : monthly ? first.AddMonths(i * stride) : first.AddDays(i * step);
            var until = hourly ? start.AddHours(1) : monthly ? start.AddMonths(stride) : start.AddDays(step);
            if (until > end) until = end;
            if (start < period.From) start = period.From;
            var range = new ListeningRange(until == start.AddDays(1) ? "Day" : "Custom", start, until);
            double value = values[i];
            string tooltip = (hourly ? start.ToString("MMM d · h tt") : range.Caption) + "   ·   " +
                (byTime ? ListeningTime(value) : $"{value:N0} " + (value == 1 ? "listen" : "listens"));
            var bar = Box(null, value == 0 ? Line : Accent, 4, height: value == 0 ? 2 : Math.Max(4, height * value / peak));
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            bar.MaxWidth = 64;
            var column = Pad(bar, count > 20 ? 3 : 5, 0);
            column.Height = height;
            if (hourly || start > DateTime.Today)
            {
                column.Background = Brushes.Transparent;
                column.ToolTip = tooltip;
                Place(bars, column, 0, i);
            }
            else Place(bars, Btn(column, () => SetPeriod(range), tooltip), 0, i);
        }
        string Label(int i)
        {
            var d = hourly ? first.AddHours(i) : monthly ? first.AddMonths(i * stride) : first.AddDays(i * step);
            return d.ToString(hourly ? "h tt" : monthly ? months > 12 ? "MMM yy" : "MMM" : days == 7 ? "ddd" : "MMM d");
        }
        var labels = Cols(Enumerable.Repeat("*", count).ToArray());
        int every = (int)Math.Ceiling(count / (BodyWidth < 1100 ? 6d : 9d));
        for (int i = 0; i < count; i += every)
        {
            var text = T(Label(i), 15, 400, Muted);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.Margin = new Thickness(i == 0 ? 0 : -32, 0, i == count - 1 ? 0 : -32, 0);
            if (i == 0 || i == count - 1) text.Margin = new Thickness(0);
            if (count > 15 && i == 0) { text.HorizontalAlignment = HorizontalAlignment.Left; text.Margin = new Thickness(0, 0, -36, 0); }
            if (count > 15 && i == count - 1) { text.HorizontalAlignment = HorizontalAlignment.Right; text.Margin = new Thickness(-36, 0, 0, 0); }
            Place(labels, text, 0, i);
        }
        Place(plot, labels, 1);
        string unit = hourly ? (dated.Any(e => e.Since != null) ? "Report hour" : "Hourly") : monthly ? stride > 1 ? $"Every {stride} months" : "Monthly" : step == 1 ? "Daily" : "Weekly";
        return Panel(plot, unit);
    }

    FrameworkElement Rankings(ListenEntry[] entries, string mode, ListenEntry? seed)
    {
        bool history = mode == "History";
        var rows = ListeningLog.Rank(entries, mode, byTime);
        var tabs = H();
        if (!detail.StartsWith("Tracks/"))
        {
            string[] options = detail == "" ? ["Tracks", "Albums", "Artists", "History"] : ["Tracks", "History"];
            foreach (var name in options)
            {
                var label = T(name, 20, 600, name == mode ? Ink : Muted);
                var line = Pad(label, 0, 0, 0, 9);
                line.BorderThickness = new Thickness(0, 0, 0, 3);
                line.BorderBrush = name == mode ? BrushOf(Accent) : Brushes.Transparent;
                tabs.Children.Add(Btn(line, () => { if (detail == "") statsTab = name; else scopedHistory = name == "History"; Render(); }, "Show " + name.ToLowerInvariant()));
                tabs.Children.Add(Gap(28));
            }
        }
        else tabs.Children.Add(T("Listening history", 22, 650));
        if (detail != "")
        {
            if (seed != null)
            {
                var s = seed.Track;
                bool artist = detail.StartsWith("Artists/");
                if (detail.StartsWith("Tracks/")) tabs.Children.Add(Gap(24));
                tabs.Children.Add(Link(artist ? "View artist" : "View album", () =>
                {
                    if (artist) Navigate("Artists", s.AlbumArtist);
                    else Album(s);
                }));
            }
        }
        var right = H();
        if (history) right.Children.Add(T("Local time", 16, 400, Muted));
        else
        {
            foreach (var time in new[] { false, true })
            {
                var text = T(time ? "Listening time" : "Listens", 16, 500, time == byTime ? Accent : Muted);
                right.Children.Add(Btn(Right(text), () => { byTime = time; Render(); }, "Sort by " + text.Text, 34, time ? 163 : 103));
            }
        }
        var heading = Pair(tabs, Pad(right, 0, 0, 26, 0));
        if (rows.Length == 0)
            return Card(FillBelow(heading, Center(T(history ? "No dated listens in this period" : "No listens in this period", 18, 400, Muted))), 22);
        double Value(ListenEntry e) => byTime ? e.Seconds : e.Count;
        double max = Math.Max(1, Value(rows[0]));
        var list = new SongList(rows.Length, i =>
        {
            var item = rows[i];
            var s = item.Track;
            var grid = history ? Cols("64", "*", "126", "295") : Cols("58", "64", "1.45*", "*", "103", "163");
            int offset = history ? 0 : 1;
            if (!history) Place(grid, T($"{i + 1}.", 17, 400, Muted));
            Place(grid, LeftAligned(Art(s.Cover, 48)), 0, offset);
            var name = item.Label(mode);
            var label = V(T(name, 19, 550));
            if (mode != "Artists")
            {
                label.Children.Add(Space(3));
                label.Children.Add(T(mode == "Albums" ? s.AlbumArtist : s.Artist, 16, 400, Muted));
            }
            label.VerticalAlignment = VerticalAlignment.Center;
            Place(grid, Pad(label, 0, 0, 15, 0), 0, offset + 1);
            string hint = name;
            if (history)
            {
                var at = item.At!.Value;
                string stamp = at.ToString("MMM d, yyyy · h:mm:ss tt");
                if (item.Since is DateTime previous)
                {
                    stamp = previous.Year == at.Year ? $"{previous:MMM d} – {at:MMM d, yyyy}" : $"{previous:MMM d, yyyy} – {at:MMM d, yyyy}";
                    if (previous.Date == at.Date) stamp = $"{at:MMM d, yyyy} · {previous:HH:mm}–{at:HH:mm}";
                    hint = $"{previous:g} – {at:g} · WMPL snapshot interval";
                }
                Place(grid, Right(T($"{item.Count:N0} " + (item.Count == 1 ? "listen" : "listens"), 17, 400, Muted)), 0, 2);
                var dates = V(Right(T(stamp, 17)), Space(3), Right(T(item.Since == null ? "Opacity" : "WMPL interval", 15, 400, Muted)));
                dates.VerticalAlignment = VerticalAlignment.Center;
                Place(grid, dates, 0, 3);
            }
            else
            {
                double fraction = Value(item) / max;
                var meter = new Grid { Height = 6 };
                meter.ColumnDefinitions.Add(new() { Width = new GridLength(fraction, GridUnitType.Star) });
                meter.ColumnDefinitions.Add(new() { Width = new GridLength(1 - fraction, GridUnitType.Star) });
                Place(meter, Box(null, Accent, 3));
                Place(grid, Box(meter, Line, 3, height: 6), 0, 3);
                Place(grid, Right(T($"{item.Count:N0}", 18, 500, byTime ? Muted : Ink)), 0, 4);
                Place(grid, Right(T(ListeningTime(item.Seconds), 18, 500, byTime ? Ink : Muted)), 0, 5);
            }
            var button = Btn(Pad(grid, 8, 0, 16, 0), () =>
            {
                if (history && detail.StartsWith("Tracks/")) Album(s);
                else Navigate("Stats", (history ? "Tracks" : mode) + "/" + item.Key(mode));
            }, hint, 68, surface: true);
            button.Margin = new Thickness(0, 0, 10, 0);
            return button;
        });
        return Card(FillBelow(V(heading, Space(10), Rule()), list, 6), 22);
    }
}
