using System.Threading;
namespace Opal;

internal static class Availability
{
    // A slow or disconnected volume must never occupy the dispatcher or spawn a worker per row.
    static readonly SemaphoreSlim workers = new(2);
    internal static async Task<HashSet<string>> Missing(Song[] tracks, CancellationToken token)
    {
        await workers.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var offline = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var checkedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var track in tracks)
                {
                    token.ThrowIfCancellationRequested();
                    var path = track.Path;
                    if (!seen.Add(path)) continue;
                    var root = Path.GetPathRoot(path) ?? "";
                    if (offline.Contains(root) || !File.Exists(path))
                    {
                        missing.Add(path);
                        if (root != "" && checkedRoots.Add(root) && !Directory.Exists(root))
                            offline.Add(root);
                    }
                }
                return missing;
            }, token).ConfigureAwait(false);
        }
        finally { workers.Release(); }
    }
}

internal partial class Shell
{
    sealed class Visit(string key, string name, Song[] tracks)
    {
        internal readonly string Key = key, Name = name;
        internal readonly Song[] Tracks = tracks;
        internal readonly CancellationTokenSource Stop = new();
        internal Task? Pending;
        internal Button? Badge;
        internal bool Deferred;
        internal Song[] Missing => Tracks.Where(s => s.Missing).DistinctBy(s => s.Id).ToArray();
    }

    Visit? visit;
    readonly Dictionary<string, HashSet<string>> notified = new();
    int playRequest;

    void LeaveCollection()
    {
        visit?.Stop.Cancel();
        visit?.Stop.Dispose();
        visit = null;
        playRequest++;
    }

    Button AvailabilityBadge(string name, Song[] tracks)
    {
        var key = page + "\n" + (page == "Album" ? detail : name);
        if (visit == null || visit.Key != key || !visit.Tracks.Select(s => s.Id).SequenceEqual(tracks.Select(s => s.Id)))
        {
            LeaveCollection();
            visit = new(key, name, tracks);
            visit.Pending = CheckVisit(visit);
        }
        var current = visit;
        current.Badge = Btn(T("", 16, 550, WarningInk), () => MissingDialog(current.Missing, current.Name));
        UpdateBadge(current);
        return current.Badge;
    }

    static void UpdateBadge(Visit current)
    {
        if (current.Badge is not Button badge) return;
        int count = current.Missing.Length;
        var label = $"{count:N0} unavailable";
        var text = (TextBlock)badge.Content;
        text.Text = label;
        text.TextDecorations = TextDecorations.Underline;
        badge.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        badge.ToolTip = "Review unavailable tracks";
        System.Windows.Automation.AutomationProperties.SetName(badge, label);
    }

    async Task CheckVisit(Visit current)
    {
        try
        {
            var missing = await Availability.Missing(current.Tracks, current.Stop.Token);
            if (visit != current || closing) return;
            foreach (var track in current.Tracks) track.Missing = missing.Contains(track.Path);
            foreach (var line in Descendants<TrackLine>(host)) line.Mark(song?.Id);
            UpdateBadge(current);
            NotifyUnavailable(current);
        }
        catch (OperationCanceledException) when (current.Stop.IsCancellationRequested) { }
    }

    void NotifyUnavailable(Visit current)
    {
        if (visit != current || closing) return;
        current.Deferred = false;
        var affected = current.Missing;
        if (affected.Length == 0)
        {
            notified.Remove(current.Key);
            return;
        }
        var ids = affected.Select(s => s.Id).ToHashSet();
        var prior = notified.GetValueOrDefault(current.Key);
        prior?.IntersectWith(ids);
        if (prior != null && ids.IsSubsetOf(prior)) return;
        if (overlay != null || carrying != null)
        {
            current.Deferred = true;
            return;
        }
        notified[current.Key] = ids;
        MissingDialog(affected, current.Name);
    }

    async void StartCollection(Song[] tracks, bool shuffled, Mix? playlist = null)
    {
        if (visit is not Visit current || tracks.Length == 0) return;
        int request = ++playRequest;
        if (current.Pending == null || current.Pending.IsCompleted)
            current.Pending = CheckVisit(current);
        await current.Pending;
        if (visit != current || request != playRequest || closing) return;
        PlayCollection(tracks, shuffled, playlist);
    }

    async void PlayTrack(Song[] items, int index = 0, Mix? playlist = null)
    {
        int request = ++playRequest;
        var track = items[index];
        if (visit?.Pending is { IsCompleted: false } check) await check;
        if (request != playRequest || closing) return;
        var missing = await Availability.Missing([track], default);
        if (request != playRequest || closing) return;
        track.Missing = missing.Count > 0;
        if (visit != null)
        {
            UpdateBadge(visit);
            if (notified.TryGetValue(visit.Key, out var seen))
            {
                if (track.Missing) seen.Add(track.Id);
                else seen.Remove(track.Id);
            }
        }
        foreach (var line in Descendants<TrackLine>(host)) line.Mark(song?.Id);
        Play(items, index, playlist);
    }

    static TextBlock Explanation(string content)
    {
        var text = T(content, 17, 400, Muted);
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    void MissingDialog(Song[] tracks, string name)
    {
        if (tracks.Length == 0 || overlay != null) return;
        string title = tracks.Length == 1 ? "1 track is unavailable" : $"{tracks.Length:N0} tracks are unavailable";
        var buttons = H(ActionButton("Dismiss", Dismiss));
        if (visit is Visit current && current.Tracks.Any(t => t.Id == tracks[0].Id))
        {
            buttons.Children.Add(Gap(12));
            buttons.Children.Add(ActionButton("Check again", () =>
            {
                Dismiss();
                current.Pending = CheckVisit(current);
            }));
        }
        if (tracks.Any(t => t.Path != "" && t.Seconds > 0))
        {
            buttons.Children.Add(Gap(12));
            buttons.Children.Add(ActionButton("Locate tracks", () =>
            {
                var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder to search for these tracks" };
                if (picker.ShowDialog(this) == true) LocateTracks(tracks, picker.FolderName);
            }, true));
        }
        var description = tracks.All(t => t.Path == "")
            ? "These playlist entries have no file path. Refresh the library to import the original tracks."
            : "Files may have moved or a drive may be disconnected.";
        if (visit?.Tracks.Any(s => !s.Missing) == true)
            description += " Play and Shuffle will skip unavailable tracks.";
        var label = T(name, 19, 600);
        label.ToolTip = name;
        Dialog(title, V(label, Space(10), Explanation(description), Space(26), Right(buttons)), 580);
    }

    CancellationTokenSource? locating;
    async void LocateTracks(Song[] tracks, string folder)
    {
        Dialog("Locating tracks", V(Explanation(folder), Space(24), Right(ActionButton("Cancel", Dismiss))), 580);
        using var search = locating = new CancellationTokenSource();
        var token = search.Token;
        try
        {
            var matches = await Task.Run(() => db.FindMoves(tracks, folder, token), token);
            if (token.IsCancellationRequested || closing) return;
            if (matches.Length == 0)
                RelocationMessage("No matches found", "Try a different folder or reconnect the drive. Files already in the library and previous match decisions are left alone.");
            else ReviewMoves(matches);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { if (!closing && !token.IsCancellationRequested) RelocationMessage("Couldn’t search this folder", e.Message); }
        finally { if (locating == search) locating = null; }
    }

    void RelocationMessage(string title, string body) =>
        Dialog(title, V(Explanation(body), Space(24), Right(ActionButton("Done", Dismiss, true))), 580);

    void ReviewMoves(Relocation[] matches)
    {
        var sources = matches.CountBy(m => m.From.Id).ToDictionary();
        var targets = matches.CountBy(m => m.To.Id).ToDictionary();
        var selected = matches.Where(m => sources[m.From.Id] == 1 && targets[m.To.Id] == 1).ToHashSet();
        var apply = ActionButton("Relink selected", () => SaveMoves(selected.ToArray()), true);
        var count = T("", 16, 500, Muted);
        void Update()
        {
            count.Text = $"{selected.Count:N0} selected";
            apply.IsEnabled = selected.Count > 0;
        }
        Update();
        static string Location(string path) => path.Length <= 61 ? path : Path.GetPathRoot(path) + "…" + path[^56..];
        var rows = new SongList(matches.Length, i =>
        {
            var match = matches[i];
            var (from, to) = match;
            var text = V(T(from.Title, 18, 600), T("From   " + Location(from.Path), 15, 400, Muted),
                T("To        " + Location(to.Path), 15, 500, Accent));
            text.ToolTip = from.Path + "\n" + to.Path;
            var pick = Btn(Pair(Pad(text, 8, 0, 10, 0), T("", 16, 500)), () =>
            {
                if (!selected.Remove(match))
                {
                    selected.RemoveWhere(m => m.From.Id == from.Id || m.To.Id == to.Id);
                    selected.Add(match);
                }
                Update();
                foreach (var button in Descendants<Button>(overlay!))
                    if (button.Tag is Relocation item) Mark(button, item);
            }, from.Title + " · " + to.Path, 82, surface: true);
            pick.Padding = new Thickness(4, 0, 14, 0);
            pick.Tag = match;
            Mark(pick, match);
            return pick;
        });
        void Mark(Button button, Relocation item)
        {
            bool chosen = selected.Contains(item);
            button.Background = chosen ? BrushOf(Selected) : Brushes.Transparent;
            var state = (TextBlock)((Grid)button.Content).Children[1];
            state.Text = chosen ? "Selected" : "Select";
            state.Foreground = BrushOf(chosen ? Accent : Muted);
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, state.Text);
        }
        rows.Height = Math.Min(300, 86 * matches.Length);
        Dialog("Review matches", V(Explanation("Select one new path per track. Ambiguous matches start unselected. Only library references will change."),
            Space(16), rows, Space(20), Pair(count, H(ActionButton("Cancel", Dismiss), Gap(12), apply))), 760);
    }

    async void SaveMoves(Relocation[] selected)
    {
        if (importing || saving || reading)
        {
            RelocationMessage("Library busy", "Wait for the current operation to finish and try again.");
            return;
        }
        importing = true;
        Dialog("Relinking tracks", Explanation("Checking the selected files…"), 580);
        var progress = overlay;
        try
        {
            await Task.Run(() => db.ConfirmMoves(selected));
            // Preserve the existing song objects shared by the player, queue and playlists.
            LeaveCollection();
            foreach (var (from, to) in selected)
            {
                var track = indexById.GetValueOrDefault(from.Id, from);
                track.Id = to.Id;
                track.Path = to.Path;
                track.Missing = false;
                indexById[to.Id] = track;
            }
            listening = null;
            if (overlay == progress) Dismiss();
            Render();
        }
        catch (Exception e) { if (!closing) RelocationMessage("Couldn’t relink tracks", e.Message); }
        finally { importing = false; }
    }
}
