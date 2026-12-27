namespace Opal;

internal partial class Shell
{
    // The chooser and direct drops share duplicate handling. Compare resolved IDs
    // (including old paths) without rewriting any existing playlist entries.
    void CopyTo(Transfer batch, Mix[] targets)
    {
        if (batch.Tracks.Length == 0 || targets.Length == 0 ||
            targets.Any(m => !mixes.Contains(m) || !batch.CanAddTo(m))) return;
        var incoming = batch.Tracks.Select(s => s.Id).ToArray();
        var unique = targets.ToDictionary(m => m,
            m => Mix.Unique(Entries(m).Select(s => s.Id), incoming));
        int duplicates = unique.Values.Sum(rows => incoming.Length - rows.Length);
        string destination = targets.Length == 1 ? targets[0].Name : $"{targets.Length} playlists";
        void Add(bool keep)
        {
            bool added = false;
            foreach (var list in targets)
            {
                var ids = keep ? incoming : unique[list];
                if (ids.Length == 0) continue;
                list.Append(ids, true);
                added = true;
            }
            if (added) db.Put("mixes", mixes);
            Dismiss();
            ClearSelection();
            PreserveOrderScroll(Render);
            ShowCopyResult(added ? "Added to " + destination : "Already in " + destination);
        }
        if (duplicates == 0) { Add(true); return; }
        Dialog("Already in playlist", V(T($"{duplicates:N0} duplicate {(duplicates == 1 ? "entry" : "entries")} in {destination}", 18, 400, Muted),
            Space(28), Right(H(ActionButton("Cancel", Dismiss), Gap(12), ActionButton("Skip duplicates", () => Add(false)),
                Gap(12), ActionButton("Keep all", () => Add(true), true)))), 560);
    }

    Border? copyResult;
    async void ShowCopyResult(string message)
    {
        if (copyResult != null) frame.Children.Remove(copyResult);
        var toast = copyResult = Box(Pad(T(message, 17, 550), 20, 12), "Dialog", 12);
        toast.MaxWidth = 520;
        toast.IsHitTestVisible = false;
        toast.HorizontalAlignment = HorizontalAlignment.Center;
        toast.VerticalAlignment = VerticalAlignment.Bottom;
        toast.Margin = new Thickness(0, 0, 0, 46);
        toast.BorderThickness = new Thickness(1);
        toast.BorderBrush = BrushOf(Line);
        Place(frame, toast, 1);
        await Task.Delay(1800);
        frame.Children.Remove(toast);
        if (toast == copyResult) copyResult = null;
    }

    void ChooseTargets(Transfer batch)
    {
        if (batch.Tracks.Length == 0) return;
        var chosen = new HashSet<Mix>();
        var targets = VisibleMixes.Where(batch.CanAddTo).ToArray();
        var add = ActionButton("Add", () => CopyTo(batch, chosen.ToArray()), true);
        add.IsEnabled = false;
        var list = new SongList(targets.Length, i =>
        {
            var mix = targets[i];
            var row = Cols("50", "*", "a");
            var check = new Grid();
            Place(row, check);
            Place(row, T(mix.Name, 19, 500), 0, 1);
            Place(row, Pad(T($"{mix.Keys.Count:N0} tracks", 16, 400, Muted), 12, 0), 0, 2);
            var button = Btn(row, () => { }, mix.Name, 54, surface: true);
            button.Margin = new Thickness(0, 0, 0, 3);
            void Update()
            {
                bool on = chosen.Contains(mix);
                check.Children.Clear();
                Place(check, CheckMark(on));
                button.Background = on ? BrushOf(Selected) : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, on ? "Selected" : "Not selected");
            }
            button.Click += (_, _) =>
            {
                if (!chosen.Remove(mix)) chosen.Add(mix);
                Update();
                add.IsEnabled = chosen.Count > 0;
                var label = chosen.Count > 1 ? $"Add to {chosen.Count} playlists" : "Add";
                ((TextBlock)add.Content).Text = label;
                System.Windows.Automation.AutomationProperties.SetName(add, label);
            };
            Update();
            return button;
        });
        list.Height = Math.Min(335, targets.Length * 57);
        var create = ActionButton("New playlist", () => NewPlaylist(batch.Tracks));
        Dialog("Add to playlists", V(T(batch.Label, 17, 500, Muted), Space(14), Rule(), Space(10),
            targets.Length == 0 ? T("Create a playlist to add these tracks.", 18) : list,
            Space(20), Pair(LeftAligned(create), H(ActionButton("Cancel", Dismiss), Gap(12), add))), 620);
    }
}
