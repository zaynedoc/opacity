using System.Globalization;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    Task<ListeningLog>? listening;
    Task statisticsReady = Task.CompletedTask;
    ListeningRange period = ListeningRange.Lifetime;
    bool byTime;
    string statsTab = "Tracks", detailTab = "Tracks";

    static string DurationText(double seconds)
    {
        long n = (long)Math.Round(seconds);
        return n >= 3600 ? $"{n / 3600:N0}h {n / 60 % 60}m" : n >= 60 ? $"{n / 60}m {n % 60}s" : $"{n}s";
    }

    Control HistoryPage()
    {
        var grid = GridOf();
        grid.Put(Label("Reading listening history…"));
        statisticsReady = LoadStatistics(grid, generation);
        return grid;
    }

    async Task LoadStatistics(Grid grid, int request)
    {
        var tracks = songs;
        var detail = page.Key;
        var range = period;
        var time = byTime;
        var mode = detail.StartsWith("Tracks/") ? "History" : detail == "" ? statsTab : detailTab;
        try
        {
            var log = await (listening ??= Task.Run(() => db.ReadListening(tracks)));
            if (closed || generation != request) return;
            var result = await Task.Run(() =>
            {
                var source = ListeningLog.Scope(log.Entries, detail);
                var current = source.Where(e => range.Contains(e.At)).ToArray();
                var prior = range.Shift(-1);
                var previous = range == ListeningRange.Lifetime ? [] : source.Where(e => prior.Contains(e.At)).ToArray();
                return (Seed: source.FirstOrDefault(), Rows: ListeningLog.Rank(current, mode, time),
                    Chart: ListeningActivity.Build(current, range, time), Count: current.Sum(e => e.Count),
                    Seconds: current.Sum(e => e.Seconds), Undated: current.Where(e => e.At == null).Sum(e => e.Count),
                    Before: previous.Sum(e => time ? e.Seconds : e.Count));
            });
            if (closed || generation != request) return;
            grid.Children.Clear();
            var name = detail == "" ? "Listening stats" : result.Seed?.Label(detail.Split('/')[0]) ?? "Unavailable";
            var title = Label(name, 25, true);
            ToolTip.SetTip(title, name);
            var heading = GridOf("Auto,*");
            if (detail != "") heading.Put(ButtonOf("All music", () => Go("History"), "outline")).Margin = new(0, 0, 12, 0);
            heading.Put(title, 1);
            var content = grid.Put(GridOf("*", "Auto,Auto,*"));
            content.RowSpacing = 14;
            content.Put(Pair(heading, DateControls()));
            bool lifetime = period == ListeningRange.Lifetime;
            double value = time ? result.Seconds : result.Count;
            string comparison = lifetime ? $"{result.Undated:N0} undated listens" : result.Before == 0
                ? "No previous activity" : $"{(value / result.Before - 1) * 100:+0.#;-0.#;0}% vs previous period";
            var totals = Stack(3, Label(lifetime ? "All-time listens" : "Listens", 13, false, "sub"),
                Label($"{result.Count:N0}", 27, true), Label("Listening time", 13, false, "sub"),
                Label(DurationText(result.Seconds), 22, true), Label(comparison, 13, false, "sub"));
            totals.VerticalAlignment = VerticalAlignment.Center;
            if (!lifetime) ToolTip.SetTip(totals, range.Shift(-1).Caption + "  ·  " +
                (time ? DurationText(result.Before) : $"{result.Before:N0} listens"));
            var cards = content.Put(GridOf(BodyWidth < 1080 ? "222,*" : "256,*"), 0, 1);
            cards.ColumnSpacing = 15;
            cards.Put(Panel(totals, 15));
            cards.Put(Activity(result.Chart), 1);
            content.Put(Rankings(result.Rows, mode, result.Seed), 0, 2);
        }
        catch (Exception ex)
        {
            if (closed || request != generation) return;
            grid.Children.Clear();
            grid.Put(Center("Couldn’t load history", ex.Message, ButtonOf("Retry", () => { listening = null; ShowPage(); })));
            if (Program.Capture != null) { Program.Result = 1; Console.Error.WriteLine(ex); }
        }
    }

    void SetPeriod(ListeningRange next) { period = next; ShowPage(); }

    Control DateControls()
    {
        Button picker = null!;
        picker = ButtonOf(period.Mode + "  ⌄", () =>
        {
            var options = new[] { "Day", "Week", "Month", "Year", "All time" }
                .Select(mode => (mode, (Action)(() => SetPeriod(ListeningRange.At(mode, DateTime.Today))))).ToList();
            options.Add(("Custom dates…", CustomDates));
            Menu(picker, options.ToArray());
        }, "outline", "Select timeframe · " + period.Mode);
        if (period == ListeningRange.Lifetime) return picker;
        var prev = ButtonOf(Glyph("M17 4 L9 12 L17 20", 14), () => SetPeriod(period.Shift(-1)), "icon", "Previous period");
        var next = ButtonOf(Glyph("M9 4 L17 12 L9 20", 14), () => SetPeriod(period.Shift(1)), "icon", "Next period");
        prev.IsEnabled = period.Shift(-1).From.Year >= 1900;
        next.IsEnabled = period.Until <= DateTime.Today;
        return Line(4, prev, ButtonOf(period.Caption, CustomDates), next, picker);
    }

    void CustomDates()
    {
        string Date(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var from = Field("From", Date(period == ListeningRange.Lifetime ? DateTime.Today.AddDays(-29) : period.From));
        var end = Field("Through", Date(period.Until > DateTime.Today ? DateTime.Today : period.Until.AddDays(-1)));
        var dates = GridOf("*,*");
        dates.ColumnSpacing = 12;
        dates.Put(Stack(6, Label("From"), from));
        dates.Put(Stack(6, Label("Through"), end), 1);
        var error = Explanation("");
        void Apply()
        {
            if (ListeningRange.Custom(from.Text, end.Text, DateTime.Today) is not { } range)
            {
                error.Text = "Enter dates in order from 1900 through today.";
                return;
            }
            Dismiss();
            SetPeriod(range);
        }
        foreach (var input in new[] { from, end })
            input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Apply(); } };
        Dialog("Custom dates", Stack(12, Explanation("Both dates are included. Use YYYY-MM-DD."),
            dates, error, Actions("Apply", Apply)), 500, from);
    }

    Button Metric(bool time, bool tabStyle = false)
    {
        var button = ButtonOf(time ? "Listening time" : "Listens", () => { byTime = time; ShowPage(); },
            tabStyle ? time == byTime ? "tab current" : "tab" : time == byTime ? "major" : "");
        button.FontSize = 13;
        return button;
    }

    Control Activity(ListeningActivity chart)
    {
        var head = Pair(Line(12, Label("Activity", 19, true), Label(chart.Unit, 13, false, "sub")),
            Line(4, Metric(false), Metric(true)));
        if (chart.Bins.Length == 0) return Panel(PageWith(head, Label("No dated listens in this period", 14, false, "sub")), 15);
        int height = BodyHeight > 805 ? 98 : BodyHeight < 635 ? 38 : 72;
        int count = chart.Bins.Length;
        var bars = GridOf(string.Join(",", Enumerable.Repeat("*", count)), $"{height},22");
        double max = Math.Max(1, chart.Bins.Max(b => b.Value));
        int every = (int)Math.Ceiling(count / (BodyWidth < 1100 ? 6d : 9d));
        for (int i = 0; i < count; i++)
        {
            var bin = chart.Bins[i];
            var bar = new Border { Height = bin.Value == 0 ? 2 : Math.Max(4, height * bin.Value / max),
                MaxWidth = 60, CornerRadius = new(3), VerticalAlignment = VerticalAlignment.Bottom }
                .Style(bin.Value == 0 ? "rule" : "accent");
            var hint = (chart.Hourly ? bin.Range.From.ToString("MMM d · h tt") : bin.Range.Caption) +
                "  ·  " + (byTime ? DurationText(bin.Value) : $"{bin.Value:N0} listens");
            bool drill = !chart.Hourly && bin.Range.From <= DateTime.Today;
            var button = ButtonOf(bar, () => { if (drill) SetPeriod(bin.Range); }, "", hint);
            button.VerticalContentAlignment = VerticalAlignment.Bottom;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.VerticalAlignment = VerticalAlignment.Stretch;
            button.Padding = new(2, 0);
            if (!drill) button.Cursor = new Cursor(StandardCursorType.Arrow);
            bars.Put(button, i);
            if (i % every != 0) continue;
            var label = bars.Put(Label(bin.Label, 12, false, "sub"), i, 1);
            label.Margin = new(1, 0, 0, 0);
            Grid.SetColumnSpan(label, Math.Min(every, count - i));
        }
        return Panel(Stack(6, head, bars), 15);
    }

    Control Rankings(ListenEntry[] entries, string mode, ListenEntry? seed)
    {
        string detail = page.Key;
        bool history = mode == "History";
        var tabs = Line(18);
        if (detail.StartsWith("Tracks/")) tabs.Children.Add(Label("Listening history", 18, true));
        else foreach (var tab in detail == "" ? new[] { "Tracks", "Albums", "Artists", "History" } : ["Tracks", "History"])
            tabs.Children.Add(ButtonOf(tab, () =>
            {
                if (detail == "") statsTab = tab; else detailTab = tab;
                ShowPage();
            }, tab == mode ? "tab current" : "tab"));
        if (detail != "" && seed != null)
        {
            bool artist = detail.StartsWith("Artists/");
            tabs.Children.Add(ButtonOf(artist ? "View artist" : "View album",
                () => OpenRank(artist ? "Artists" : "Albums", seed.Track)));
        }
        var grid = GridOf("*", "Auto,1,*");
        grid.RowSpacing = 6;
        grid.Put(Pair(tabs, history ? Label("Local time", 13, false, "sub") : Line(28, Metric(false, true), Metric(true, true))));
        grid.Put(new Border().Style("rule"), 0, 1);
        if (entries.Length == 0) grid.Put(Label(history ? "No dated listens in this period" : "No listens in this period"), 0, 2);
        else
        {
            double Value(ListenEntry e) => byTime ? e.Seconds : e.Count;
            var rows = entries.Select((item, index) => new RankRow(item, index + 1)).ToArray();
            void Open(ListenEntry item)
            {
                if (detail.StartsWith("Tracks/")) Go("Album", item.Track.AlbumKey);
                else { detailTab = "Tracks"; Go("History", (history ? "Tracks" : mode) + "/" + item.Key(mode)); }
            }
            var list = Rows(rows, row =>
            {
                var entry = row.Item;
                var track = entry.Track;
                var line = GridOf(history ? "0,46,*,105,275" : "45,46,1.45*,*,90,126");
                if (!history) line.Put(Label(row.Position + ".", 13, false, "sub"));
                line.Put(Cover(track.Cover, 36), 1).HorizontalAlignment = HorizontalAlignment.Left;
                var text = Stack(1, Label(entry.Label(mode), 14));
                if (mode != "Artists") text.Children.Add(Label(mode == "Albums" ? track.AlbumArtist : track.Artist, 12, false, "sub"));
                text.VerticalAlignment = VerticalAlignment.Center;
                line.Put(text, 2).Margin = new(0, 0, 15, 0);
                string hint = entry.Label(mode);
                if (history)
                {
                    string stamp = entry.Since is DateTime earlier ? $"{earlier:g} – {entry.At:g}" : $"{entry.At:MMM d, yyyy · h:mm:ss tt}";
                    line.Put(Label(entry.Count == 1 ? "1 listen" : $"{entry.Count:N0} listens", 14), 3).HorizontalAlignment = HorizontalAlignment.Right;
                    var dates = Stack(1, Label(stamp, 13), Label(entry.Since == null ? "Opacity" : "WMPL interval", 12, false, "sub"));
                    foreach (var child in dates.Children) child.HorizontalAlignment = HorizontalAlignment.Right;
                    line.Put(dates, 4).VerticalAlignment = VerticalAlignment.Center;
                    hint += " · " + stamp;
                }
                else
                {
                    var fraction = Value(entry) / Math.Max(1, Value(entries[0]));
                    var meter = GridOf();
                    meter.ColumnDefinitions.Clear();
                    meter.ColumnDefinitions.Add(new ColumnDefinition(fraction, GridUnitType.Star));
                    meter.ColumnDefinitions.Add(new ColumnDefinition(1 - fraction, GridUnitType.Star));
                    meter.Put(new Border { Height = 5, CornerRadius = new(3) }.Style("accent"));
                    line.Put(new Border { Child = meter, CornerRadius = new(3), Height = 5 }.Style("rule"), 3);
                    line.Put(Label($"{entry.Count:N0}", 14, false, byTime ? "sub" : ""), 4).HorizontalAlignment = HorizontalAlignment.Right;
                    line.Put(Label(DurationText(entry.Seconds), 14, false, byTime ? "" : "sub"), 5).HorizontalAlignment = HorizontalAlignment.Right;
                }
                var button = ButtonOf(line, () => Open(entry), "", hint + $" · {entry.Count:N0} listens · {DurationText(entry.Seconds)}");
                button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Padding = new(0);
                return button;
            }, i => Open(entries[i]));
            grid.Put(list, 0, 2);
        }
        var panel = Panel(grid);
        panel.Padding = new(16, 9, 16, 10);
        return panel;
    }

    sealed record RankRow(ListenEntry Item, int Position);
}
