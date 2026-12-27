using System.Windows.Automation;
namespace Opal;

// An entry's position matters. Two copies of the same recording in a playlist
// must be independently selectable and retain their displayed order.
internal sealed class RowSelection
{
    readonly SortedSet<int> indices = new();
    int anchor = -1;
    internal int Count => indices.Count;
    internal bool Contains(int i) => indices.Contains(i);
    internal int[] Rows => indices.ToArray();

    internal void Toggle(int i, bool range)
    {
        if (range && anchor >= 0)
        {
            for (int n = Math.Min(i, anchor); n <= Math.Max(i, anchor); n++) indices.Add(n);
            return;
        }
        if (!indices.Remove(i)) indices.Add(i);
        anchor = i;
    }

    internal void All(int count)
    {
        indices.UnionWith(Enumerable.Range(0, count));
        anchor = 0;
    }
}

internal partial class Shell
{
    sealed record Transfer(Song[] Tracks, Mix[] Sources)
    {
        internal string Label => Tracks.Length == 1 ? "1 track" : $"{Tracks.Length:N0} tracks";
        internal bool CanAddTo(Mix list) => !list.Deleted && !Sources.Contains(list);
    }

    sealed record Choices(string Kind, string[] Keys, Func<int[], Transfer> Collect)
    {
        internal RowSelection Selected = new();
        internal Transfer Take(int i) => Collect(Selected.Contains(i) ? Selected.Rows : [i]);
    }

    Choices? selection, tableChoices;
    Border? selectionBar;

    Choices BindChoices(Choices group)
    {
        if (selection?.Kind == group.Kind)
        {
            if (selection.Keys.SequenceEqual(group.Keys))
                group.Selected = selection.Selected;
            selection = group.Selected.Count > 0 ? group : null;
        }
        return group;
    }

    void ClearSelection()
    {
        if (selection == null) return;
        selection.Selected = new();
        selection = null;
        RefreshSelection();
    }

    void SelectRows(Choices group, int index = -1)
    {
        if (selection != null && selection != group) selection.Selected = new();
        if (index < 0) group.Selected.All(group.Keys.Length);
        else group.Selected.Toggle(index, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        selection = group.Selected.Count > 0 ? group : null;
        RefreshSelection();
    }

    void RefreshSelection()
    {
        if (playerFrame == null) return;
        foreach (var pick in Descendants<PickButton>(playerFrame)) pick.Refresh();
        ShowSelectionBar();
    }

    void ShowSelectionBar()
    {
        if (playerFrame == null) return;
        if (selectionBar != null) playerFrame.Children.Remove(selectionBar);
        selectionBar = null;
        playerFrame.Children[0].Visibility = selection == null ? Visibility.Visible : Visibility.Hidden;
        if (selection is not Choices group) return;

        int count = group.Selected.Count;
        var label = T($"{count:N0} {group.Kind}{(count == 1 ? "" : "s")} selected", 21, 650);
        var handle = H(Glyph(36, Muted), Gap(16), V(label, Space(4), T("Drag to a playlist or hold over Library", 16, 400, Muted)));
        handle.Cursor = Cursors.Hand;
        Transfer Collect() => group.Collect(group.Selected.Rows);
        DragFrom(handle, Collect);
        var all = ActionButton("Select all", () => SelectRows(group));
        all.IsEnabled = count < group.Keys.Length;
        var actions = H(all, Gap(12), ActionButton("Add to playlist", () => ChooseTargets(Collect()), true),
            Gap(12), IconButton(21, "Clear selection", ClearSelection));
        selectionBar = Card(Pair(handle, actions), 20);
        Place(playerFrame, selectionBar);
    }

    static Border CheckMark(bool on)
    {
        var tick = Box(on ? Glyph(48, Bg) : null, on ? Accent : Line, 5, 21, 21);
        if (!on) tick.Background = Brushes.Transparent;
        tick.BorderBrush = BrushOf(on ? Accent : Muted);
        tick.BorderThickness = new Thickness(1.5);
        return tick;
    }

    sealed class PickButton : Button
    {
        internal Action Refresh = null!;
    }

    void AddCheck(Grid line, TextBlock value, Choices group, int index, string label, bool playlistName = false)
    {
        var pick = new PickButton
        {
            Style = (Style)Application.Current.FindResource(typeof(Button)),
            Name = "RowSelect", Width = playlistName ? 48 : 80,
            HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, playlistName ? 3 : 50, 0), ToolTip = "Select " + label
        };
        AutomationProperties.SetName(pick, "Select " + label);
        var row = (Button)line.Children[0];
        var background = row.Background;
        bool? previous = null;
        void Update()
        {
            bool selected = group.Selected.Contains(index);
            bool show = selected || group.Selected.Count > 0 || line.IsMouseOver || pick.IsKeyboardFocused;
            value.Visibility = show ? Visibility.Hidden : Visibility.Visible;
            pick.Opacity = show ? 1 : 0;
            if (previous == selected) return;
            previous = selected;
            pick.Content = CheckMark(selected);
            if (line is TrackLine track) track.Select(selected);
            else row.Background = selected ? BrushOf(Selected) : background;
            AutomationProperties.SetItemStatus(pick, selected ? "Selected" : "Not selected");
        }
        pick.Refresh = Update;
        pick.Click += (_, _) => SelectRows(group, index);
        pick.IsKeyboardFocusedChanged += (_, _) => Update();
        line.MouseEnter += (_, _) => Update();
        line.MouseLeave += (_, _) => Update();
        Place(line, pick);
        Update();
    }

    bool SelectionKey(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && (carrying != null || dragStart != null))
        {
            EndTransfer();
            return true;
        }
        if (carrying != null) return true;
        if (overlay != null || editing != null || e.OriginalSource is TextBox) return false;
        if (e.Key == Key.Escape && selection != null)
        {
            ClearSelection();
            return true;
        }
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && (selection ?? tableChoices) is Choices group)
        {
            SelectRows(group);
            return true;
        }
        if (e.Key == Key.Space && e.OriginalSource is PickButton pick)
        {
            if (!e.IsRepeat) pick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return true;
        }
        return false;
    }
}
