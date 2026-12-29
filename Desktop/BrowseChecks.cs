using System.Diagnostics;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    async Task CheckBrowse(string output, Song[] tracks)
    {
        var log = await Task.Run(() => db.ReadListening(songs));
        Diagnostics.Check(log.Entries.Sum(e => e.Count) == 15000 && log.Baseline == 10000 &&
            ListeningLog.Rank(log.Entries, "History", false).Length == 5000, "15000 lifetime, 10000 undated, 5000 intervals");
        var report = log.Entries.First(e => e.Since != null).At!.Value;
        period = ListeningRange.At("Day", report);
        Go("History");
        await statisticsReady;
        await Task.Delay(110);
        Diagnostics.Check(PageArea.GetVisualDescendants().OfType<ListBox>().Single().ItemCount == 5000 &&
            PageArea.GetVisualDescendants().OfType<ListBoxItem>().Count() is > 0 and < 75, "bounded history rows");
        Diagnostics.Check(Leaders("Artists").Sum(e => e.Count) == 15000, "Home remains lifetime under day filter");
        byTime = true;
        SetPeriod(period.Shift(1));
        await statisticsReady;
        Diagnostics.Check(PageArea.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "No listens in this period"),
            "empty next period");
        Go("Search", "ドラマツルギー");
        RememberQuery();
        Diagnostics.Check(activeRows?.ItemCount == 1 && recentQueries[0] == "ドラマツルギー", "bilingual query and recall");
        Go("Tracks");
        await Task.Delay(140);
        activeRows!.ScrollIntoView(4999);
        await Task.Delay(180);
        Diagnostics.Check(activeRows.ContainerFromIndex(4999) != null, "last of 5000 rows reachable");
        SelectAll(trackChoices!);
        Diagnostics.Check(selection!.Selected.Count == 5000 &&
            activeRows.GetVisualDescendants().OfType<ListBoxItem>().Count() < 80, "select all without materializing rows");
        ClearSelection();
        var query = new List<double>();
        var sortTimes = new List<double>();
        for (var i = 0; i < 30; i++)
        {
            var watch = Stopwatch.StartNew();
            Go("Search", i % 2 == 0 ? "Event 0" : "ドラマツルギー");
            query.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            sort = i % 2 == 0 ? "Most played" : "Title";
            Go("Tracks");
            sortTimes.Add(watch.Elapsed.TotalMilliseconds);
            await Task.Yield();
        }
        static string Timing(List<double> times) => $"p50 {times.Order().ElementAt(14):F1} ms, p95 {times.Order().ElementAt(28):F1} ms";
        Console.WriteLine($"5000 rows, 30 dispatcher builds excluding presentation. Search {Timing(query)}. Sort {Timing(sortTimes)}.");
        Go("Settings");
        EditHome();
        await Task.Delay(100);
        Diagnostics.Check(Overlay.IsVisible && Overlay.IsKeyboardFocusWithin && !Browse.IsEffectivelyEnabled,
            "modal owns keyboard focus and blocks background");
        var homeRows = Overlay.GetLogicalDescendants().OfType<ToggleSwitch>().ToArray();
        homeRows[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        InvokeDialog("Save layout");
        Diagnostics.Check(!HomeLayout.Read(db).Visible.Contains("Recents") && page.Name == "Home", "Home visibility persisted");
        EditHome();
        InvokeDialog("Reset layout");
        InvokeDialog("Save layout");
        Diagnostics.Check(HomeLayout.Read(db).Visible.SequenceEqual(HomeLayout.Default.Order), "Home reset");
        Go("Playlists");
        var batch = new Batch([tracks[2], tracks[0], tracks[2]], []);
        EditLists(all => all.AddRange([new() { Name = "A" }, new() { Name = "B" }]));
        CopyTo(batch, mixes.Skip(1).ToArray());
        InvokeDialog("Skip duplicates");
        Diagnostics.Check(mixes.Skip(1).All(m => m.Keys.SequenceEqual([tracks[2].Id, tracks[0].Id])),
            "duplicate decision applied to both targets");
        CopyTo(batch, [mixes[1]]);
        InvokeDialog("Keep all");
        Go("Playlists", "A");
        ToggleRow(trackChoices!, 0, false);
        ToggleRow(trackChoices!, 2, false);
        MoveEntries(activeMix!, trackChoices!.Selected, 0, 3);
        Diagnostics.Check(Mix.Read(db)[1].Keys.SequenceEqual([tracks[0].Id, tracks[0].Id, tracks[2].Id, tracks[2].Id, tracks[2].Id]),
            "nonadjacent duplicate occurrences moved together in original order");
        RemoveEntries(activeMix!, [0, 3]);
        Diagnostics.Check(mixes[1].Keys.SequenceEqual([tracks[0].Id, tracks[2].Id, tracks[2].Id]), "remove exact occurrences");
        EditLists(all => all.RemoveAll(m => m.Name is "A" or "B"), "Sample");
        await WriteCsv(Path.Combine(output, "tracks.csv"), false);
        Diagnostics.Check(File.ReadLines(Path.Combine(output, "tracks.csv")).Count() == 5001, "CSV includes all tracks");
        SetZoom(80);
        Diagnostics.Check(db.Get("uiScale", 0) == 80, "interface size persisted");
        SetZoom(75);
        SetTheme("System");
        Diagnostics.Check(Application.Current!.RequestedThemeVariant == Avalonia.Styling.ThemeVariant.Default, "system theme");

        Notice.IsVisible = false;
        noticeTimer.Stop();
    }

    void InvokeDialog(string label)
    {
        var button = Overlay.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == label);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }
}
