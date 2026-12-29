using Avalonia.Platform.Storage;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    int wheelSpeed;

    void ScrollWheel(object? sender, PointerWheelEventArgs e)
    {
        if (wheelSpeed == 100 || e.Delta.Y == 0 || e.KeyModifiers != KeyModifiers.None) return;
        foreach (var pane in Parents(e.Source as Visual).OfType<ScrollViewer>())
        {
            double limit = pane.Extent.Height - pane.Viewport.Height;
            if (limit <= 0 || pane.VerticalScrollBarVisibility == Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled) continue;
            var y = Math.Clamp(pane.Offset.Y - e.Delta.Y * 48 * wheelSpeed / 100, 0, limit);
            if (y == pane.Offset.Y) continue;
            pane.Offset = new(pane.Offset.X, y);
            e.Handled = true;
            break;
        }
    }

    Control WheelControls()
    {
        var label = Label(wheelSpeed + "%");
        Button less = null!, more = null!;
        less = ButtonOf("−", () => Change(wheelSpeed - 10), "outline", "Scroll slower");
        more = ButtonOf("+", () => Change(wheelSpeed + 10), "outline", "Scroll faster");
        void Change(int value) => Run(() =>
        {
            var speed = Math.Clamp(value, 50, 200);
            db.Put("scrollSpeed", speed);
            wheelSpeed = speed;
            label.Text = speed + "%";
            Update();
        });
        void Update()
        {
            less.IsEnabled = wheelSpeed > 50;
            more.IsEnabled = wheelSpeed < 200;
        }
        Update();
        return Line(9, less, label, more, ButtonOf("Reset", () => Change(120), "outline", "Reset scroll speed"));
    }

    CancellationTokenSource? visit;
    readonly Dictionary<Page, HashSet<string>> notified = [];

    async Task CheckCollection(Song[] tracks)
    {
        using var request = new CancellationTokenSource();
        visit = request;
        await Task.Yield();
        try
        {
            var missing = await Availability.Missing(tracks, request.Token);
            if (visit != request || request.IsCancellationRequested || closed || busy) return;
            bool changed = false;
            foreach (var s in tracks)
            {
                bool offline = missing.Contains(s.Path);
                if (offline != s.Missing) { s.Missing = offline; changed = true; }
            }
            if (changed && carrying == null && selection == null) { ShowPage(); return; }
            var ids = tracks.Where(t => t.Missing).Select(t => t.Id).ToHashSet();
            if (ids.Count == 0) { notified.Remove(page); return; }
            if (carrying != null || Overlay.IsVisible || Program.Capture != null) return;
            if (!notified.TryGetValue(page, out var prior) || !ids.IsSubsetOf(prior)) MissingDialog(tracks);
            notified[page] = ids;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
        finally { if (visit == request) visit = null; }
    }

    void Shortcuts() => Dialog("Keyboard shortcuts", Stack(12,
        Pair(Label("Search library"), Label("Ctrl + F")),
        Pair(Label("Recent searches in empty search box"), Label("Down")),
        Pair(Label("Back and forward"), Label("Alt + Left / Right")),
        Pair(Label("Adjust size or reset"), Label("Ctrl + Plus / Minus / 0")),
        Pair(Label("Play or pause outside input controls"), Label("Space")),
        Pair(Label("Play focused track"), Label("Enter")),
        Pair(Label("Select tracks"), Label("Ctrl / Shift + click")),
        Pair(Label("Select all tracks"), Label("Ctrl + A")),
        Pair(Label("Move selected playlist entries"), Label("Alt + Up / Down")),
        Pair(Label("Cancel drag, selection or dialog"), Label("Esc"))), 550);

    void ExportDialog() => Prompt("Export CSV", "File name", "Music library.csv", "Save as…",
        async name =>
        {
            try
            {
                if (!name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) name += ".csv";
                if (StorageProvider.CanSave)
                {
                    var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = "Export CSV", SuggestedFileName = name, DefaultExtension = "csv",
                        FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }]
                    });
                    if (file == null) return;
                    if (file.TryGetLocalPath() is string path) { SaveCsv(path); return; }
                }
                ExportPath(name);
            }
            catch (Exception) { ExportPath(name); }
        }, name => string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            ? "Enter a valid file name." : null);

    void ExportPath(string name) => Prompt("Export CSV", "Absolute path for the CSV file", name, "Save", SaveCsv,
        path => Path.IsPathFullyQualified(path) && path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            ? null : "Enter an absolute path ending in .csv.");

    void SaveCsv(string path)
    {
        if (busy) { Notify("Wait for the library update to finish."); return; }
        if (!path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) { ExportPath(path); return; }
        if (File.Exists(path))
            Dialog("Replace CSV?", Stack(18, Explanation(path), Actions("Replace", async () =>
            {
                Dismiss();
                await WriteCsv(path, true);
            })));
        else _ = WriteCsv(path, false);
    }

    async Task WriteCsv(string path, bool replace)
    {
        if (busy) return;
        busy = true;
        try
        {
            var snapshot = songs.Select(s => s.ExportCopy()).ToArray();
            await Task.Run(() => Csv.Export(path, snapshot, replace));
            Notify($"Exported {TrackCount(snapshot.Length)}.");
        }
        catch (Exception ex) { Notify("Could not save CSV. " + ex.Message); }
        finally { busy = false; }
    }

    void MissingDialog(Song[] tracks)
    {
        if (busy) { Notify("Wait for the library update to finish."); return; }
        var missing = tracks.Where(t => t.Missing).DistinctBy(t => t.Id).ToArray();
        if (missing.Length == 0) { Notify("No unavailable tracks. Use Check files to refresh."); return; }
        var rows = Rows(missing, s => Stack(1, Label(s.Title), Label(s.Path, 13, false, "sub")));
        rows.Height = Math.Min(190, 48 * missing.Length);
        var folder = Field("Folder to search", "", "Enter a folder path or browse");
        var pick = ButtonOf("Browse…", async () =>
        {
            try
            {
                var selected = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Locate tracks" });
                if (selected.FirstOrDefault()?.TryGetLocalPath() is string path) folder.Text = path;
            }
            catch (Exception) { Notify("Enter a folder path instead."); }
        }, "outline");
        var actions = Actions("Find matches", async () =>
        {
            if (folder.Text is not string path || !Path.IsPathFullyQualified(path))
            { Notify("Enter an absolute folder path."); return; }
            Dismiss();
            await FindMoves(missing, path);
        }, ButtonOf("Check again", async () => { Dismiss(); await Reload(); Notify($"{songs.Count(s => s.Missing):N0} offline"); }, "outline"));
        Dialog(missing.Length == 1 ? "1 track is unavailable" : $"{missing.Length:N0} tracks are unavailable",
            Stack(12, Explanation("Reconnect the drive and check again, or search a new folder before importing it. Only matching tags and durations are offered."),
                rows, Pair(folder, pick), actions), 690, folder);
    }

    async Task FindMoves(Song[] missing, string path)
    {
        if (busy) return;
        busy = true;
        using var search = new CancellationTokenSource();
        Dialog("Finding matches", Stack(14, Explanation(path), ButtonOf("Cancel", Dismiss, "outline")), cancel: search.Cancel);
        try
        {
            var matches = await Task.Run(() => db.FindMoves(missing, path, search.Token));
            if (search.IsCancellationRequested) return;
            Dismiss();
            if (matches.Length == 0) Notify("No new matches found. Check the folder, tags and track lengths.");
            else ReviewMoves(matches);
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { }
        catch (Exception ex) { if (!search.IsCancellationRequested) { Dismiss(); Notify(ex.Message); } }
        finally { busy = false; }
    }

    void ReviewMoves(Relocation[] matches)
    {
        var from = matches.CountBy(m => m.From.Id).ToDictionary();
        var to = matches.CountBy(m => m.To.Id).ToDictionary();
        var selected = matches.Where(m => from[m.From.Id] == 1 && to[m.To.Id] == 1).ToHashSet();
        var target = GridOf();
        target.Height = Math.Min(260, matches.Length * 72);
        var count = Label("");
        var buttons = Actions("Relink selected", async () =>
        {
            if (selected.Count > 0) await ChangeLinks(() => db.ConfirmMoves(selected.ToArray()));
        });
        void Update()
        {
            count.Text = $"{selected.Count:N0} selected";
            buttons.Children.Last().IsEnabled = selected.Count > 0;
        }
        var list = Rows(matches, m =>
        {
            var check = new CheckBox { IsChecked = selected.Contains(m), Tag = m };
            Avalonia.Automation.AutomationProperties.SetName(check, "Select " + m.To.Path);
            check.Click += (_, _) =>
            {
                if (!selected.Remove(m))
                {
                    selected.RemoveWhere(item => item.From.Id == m.From.Id || item.To.Id == m.To.Id);
                    selected.Add(m);
                }
                foreach (var box in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(target).OfType<CheckBox>())
                    box.IsChecked = selected.Contains((Relocation)box.Tag!);
                Update();
            };
            var row = Pair(Stack(1, Label(m.From.Title), Label("From    " + m.From.Path, 13, false, "sub"),
                Label("To         " + m.To.Path, 13, false, "sub")), check);
            ToolTip.SetTip(row, m.From.Path + "\n" + m.To.Path);
            return row;
        }).Style("matches");
        target.Put(list);
        Update();
        Dialog("Review matches", Stack(14, Explanation("Choose one new path per track. Ambiguous matches start unselected. Only library references change."),
            target, Pair(count, buttons)), 740);
    }

    async Task ChangeLinks(Action change, bool review = false)
    {
        if (busy) return;
        Dismiss();
        busy = true;
        try
        {
            await Task.Run(change);
        }
        catch (Exception ex) { Notify(ex.Message); return; }
        finally { busy = false; }
        await Reload();
        if (review) ReviewLinks();
    }

    void ReviewLinks() => Run(() =>
    {
        var links = db.Links();
        if (links.Count == 0) { Notify("No track matches yet."); return; }
        var paths = db.Get("paths", new Dictionary<string, string>());
        var search = Field("Filter by folder or file");
        var panel = GridOf();
        panel.Height = 290;
        void Filter()
        {
            var items = links.Select(x => new { x.Old, x.Accepted, From = paths.GetValueOrDefault(x.Old, x.Old),
                To = paths.GetValueOrDefault(x.New, x.New) }).Where(x => (x.From + " " + x.To)
                .Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase)).ToArray();
            panel.Children.Clear();
            panel.Put(Rows(items, item =>
            {
                var row = Pair(Stack(2, Label(item.From, 13, false, "sub"), Label(item.To, 14)),
                    ButtonOf(item.Accepted ? "Undo" : "Restore", async () =>
                        await ChangeLinks(() => db.Link(item.Old, !item.Accepted), true), "outline"));
                ToolTip.SetTip(row, item.From + "\n" + item.To);
                return row;
            }));
        }
        search.TextChanged += (_, _) => Filter();
        Filter();
        Dialog("Relocated tracks", Stack(12, search, panel), 760, search);
    });
}
