namespace Opal;

internal partial class Shell
{
    Task<ListeningLog>? listening;
    ListeningRange period = ListeningRange.Lifetime;
    bool byTime, scopedHistory;
    string statsTab = "Tracks";

    static string ListeningTime(double seconds)
    {
        long n = (long)Math.Round(seconds);
        return n >= 3600 ? $"{n / 3600:N0}h {n / 60 % 60}m" : n >= 60 ? $"{n / 60}m {n % 60}s" : $"{n}s";
    }

    FrameworkElement StatsPage()
    {
        if (listening == null)
        {
            var tracks = songs.ToArray();
            listening = Task.Run(() => db.ReadListening(tracks));
            RefreshWhenReady(listening);
        }
        if (listening.IsFaulted)
            return Card(Center(H(T("Couldn’t load listening history."), Gap(14), ActionButton("Retry", () => { listening = null; Render(); }))));
        if (!listening.IsCompletedSuccessfully)
            return Card(Center(T("Loading listening history…", 19, 500, Muted)));

        var log = listening.Result;
        var source = ListeningLog.Scope(log.Entries, detail);
        var current = source.Where(x => period.Contains(x.At)).ToArray();
        var mode = detail.StartsWith("Tracks/") ? "History" : detail == "" ? statsTab : scopedHistory ? "History" : "Tracks";
        var seed = source.FirstOrDefault();
        var heading = T("Listening stats", 33, 700);
        FrameworkElement title = heading;
        if (detail != "")
        {
            string kind = detail.Split('/')[0];
            heading.Text = seed?.Label(kind) ?? "Unavailable";
            heading.ToolTip = heading.Text;
            var scoped = Cols("a", "*");
            Place(scoped, Pad(Link("All music", () => Navigate("Stats")), 0, 0, 22, 0));
            Place(scoped, heading, 0, 1);
            title = scoped;
        }
        bool compact = host.ActualHeight < 760;
        var cards = Cols(BodyWidth < 1080 ? "252" : "300", "20", "*");
        Place(cards, Totals(source, current, log, compact));
        Place(cards, Activity(current, compact), 0, 2);
        var body = Rows("50", "18", compact ? "177" : "218", "20", "*");
        Place(body, Pair(Pad(title, 0, 0, 14, 0), DateControls()));
        Place(body, cards, 2);
        Place(body, Rankings(current, mode, seed), 4);
        return body;
    }
    async void RefreshWhenReady(Task<ListeningLog> request)
    {
        await Task.Yield();
        try { await request; }
        catch (Exception) { /* StatsPage offers a retry on failure. */ }
        if (request == listening && page == "Stats" && !closing) Render();
    }
    void SetPeriod(ListeningRange next)
    {
        period = next;
        Render();
    }
    FrameworkElement DateControls()
    {
        void Preset(string mode) => SetPeriod(ListeningRange.At(mode, DateTime.Today));
        var picker = Btn(H(T(period.Mode, 18, 500), Gap(12), Glyph(51)), () =>
            Menu(("Day", () => Preset("Day")), ("Week", () => Preset("Week")), ("Month", () => Preset("Month")),
                ("Year", () => Preset("Year")), ("All time", () => Preset("All time")), ("Custom dates…", CustomDates)),
            "Select timeframe", 44, surface: true);
        picker.Padding = new Thickness(16, 0, 16, 0);
        picker.BorderBrush = BrushOf(Line);
        picker.BorderThickness = new Thickness(1);
        if (period == ListeningRange.Lifetime) return picker;
        var prev = IconButton(26, "Previous period", () => SetPeriod(period.Shift(-1)), 40);
        var next = IconButton(27, "Next period", () => SetPeriod(period.Shift(1)), 40);
        prev.IsEnabled = period.From.Year > 1900 && period.Shift(-1).From.Year >= 1900;
        next.IsEnabled = period.Until <= DateTime.Today;
        return H(prev, Btn(Pad(T(period.Caption, 18, 500), 8, 0), CustomDates, "Edit dates", 42), next, Gap(14), picker);
    }
    void CustomDates()
    {
        bool lifetime = period == ListeningRange.Lifetime;
        string Date(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var start = Field(Date(lifetime ? DateTime.Today.AddDays(-29) : period.From));
        var end = Field(Date(lifetime ? DateTime.Today : (period.Until > DateTime.Today ? DateTime.Today : period.Until.AddDays(-1))));
        var error = T("", 16, 400, WarningInk);
        bool Parse(TextBox field, out DateTime date) => DateTime.TryParseExact(field.Text.Trim(), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        void Apply()
        {
            if (!Parse(start, out var first) || !Parse(end, out var last) || first.Year < 1900 || last < first || last > DateTime.Today)
            {
                error.Text = "Enter dates in order from 1900 through today.";
                return;
            }
            Dismiss();
            SetPeriod(new("Custom", first, last.AddDays(1)));
        }
        foreach (var box in new[] { start, end })
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Apply(); } };
        Dialog("Custom dates", V(T("Both dates are included. Use YYYY-MM-DD.", 17, 400, Muted), Space(22),
            Across(Labeled("From", start), Labeled("Through", end)), Space(12), error, Space(15),
            Right(H(ActionButton("Cancel", Dismiss), Gap(12), ActionButton("Apply", Apply, true)))), 540, start);
        start.SelectAll();
    }
    FrameworkElement Totals(ListenEntry[] source, ListenEntry[] current, ListeningLog log, bool compact)
    {
        var lifetime = period == ListeningRange.Lifetime;
        var prior = period.Shift(-1);
        var previous = lifetime ? [] : source.Where(e => prior.Contains(e.At)).ToArray();
        var listens = current.Sum(e => e.Count);
        var seconds = current.Sum(e => e.Seconds);
        var unknown = source.Where(e => e.At == null).Sum(e => e.Count);
        var caption = lifetime ? "All-time listens" : "Listens";
        void Explain()
        {
            var notes = T("Opacity records a listen at natural completion after at least half the track has played. " +
                "Listening time is estimated from track length.\n\nWMPL changes use the ending snapshot’s local date. " +
                "History shows the observed intervals. Only dated listens appear in the chart and date filters.\n\n" +
                (detail == "" ? $"{log.Baseline:N0} listens predate tracking. {unknown - log.Baseline:N0} more have no recorded interval."
                              : $"{unknown:N0} listens have no recorded interval."), 18, 400, Muted);
            notes.TextWrapping = TextWrapping.Wrap;
            Dialog("How listens are counted", V(notes, Space(28), Right(ActionButton("Done", Dismiss, true))), 600);
        }
        var layout = V(Pair(T(caption, 17, 500, Muted), Link("Info", Explain)),
            T($"{listens:N0}", compact ? 30 : 36, 700), Space(compact ? 4 : 12), T("Listening time", 17, 500, Muted),
            T(ListeningTime(seconds), compact ? 26 : 30, 600), Space(compact ? 6 : 12));
        if (lifetime)
            layout.Children.Add(T($"{unknown:N0} undated listens", 16, 400, Muted));
        else
        {
            double before = byTime ? previous.Sum(e => e.Seconds) : previous.Sum(e => e.Count);
            double now = byTime ? seconds : listens;
            var comparison = T(before == 0 ? "No previous activity" : $"{(now / before - 1) * 100:+0.#;-0.#;0}% vs previous period", 16, 500, Accent);
            comparison.ToolTip = $"{prior.Caption}  ·  {previous.Sum(e => e.Count):N0} listens  ·  {ListeningTime(previous.Sum(e => e.Seconds))}";
            layout.Children.Add(comparison);
        }
        layout.VerticalAlignment = VerticalAlignment.Center;
        return Card(layout, compact ? 14 : 20);
    }
}
