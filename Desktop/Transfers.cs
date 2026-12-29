using Avalonia.Automation;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    sealed record Choices(int Count, string Kind, Func<int[], Batch> Get)
    {
        public RowSelection Selected { get; set; } = new();
    }

    sealed record Site(string Label, Action? Open = null, Func<Batch>? Take = null, Mix? Target = null,
        Choices? Group = null, int Index = -1, Mix? Order = null, bool Picker = false, int? QueueVersion = null, bool Create = false);
    Choices? selection, trackChoices;
    Site? pressed, hover;
    Batch? carrying;
    IPointer? pointer;
    Point origin, location;
    long hoverStart;
    bool opened;
    readonly DispatcherTimer dwell = new() { Interval = TimeSpan.FromMilliseconds(35) };

    Batch SelectedBatch(Choices choices, int index) =>
        choices.Get(selection == choices && choices.Selected.Contains(index) ? choices.Selected.Rows : [index]);

    void ToggleRow(Choices group, int index, bool range)
    {
        if (selection != group) ClearSelection();
        selection = group;
        group.Selected.Toggle(index, range);
        if (group.Selected.Count == 0) ClearSelection(); else DrawSelection();
    }

    void SelectAll(Choices choices)
    {
        if (selection != choices) ClearSelection();
        selection = choices;
        choices.Selected.All(choices.Count);
        DrawSelection();
    }

    void ClearSelection()
    {
        if (selection == null) return;
        selection.Selected = new();
        selection = null;
        SelectionBar.Child = null;
        SelectionBar.IsVisible = false;
        Mini.IsVisible = true;
        MarkVisible();
    }

    void MarkRow(ListBoxItem row, Choices choices, int index)
    {
        bool selected = selection == choices && choices.Selected.Contains(index);
        row.Classes.Set("choosing", selection == choices);
        row.Classes.Set("picked", selected);
        if (row.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(c => c.Classes.Contains("selectTrack")) is { } mark)
            mark.IsChecked = selected;
        AutomationProperties.SetItemStatus(row, selected ? "Selected" : "");
    }

    void MarkVisible()
    {
        foreach (var control in PageArea.GetVisualDescendants().OfType<Control>())
            if (control.Tag is Site { Group: { } group, Index: >= 0 } site &&
                control.FindAncestorOfType<ListBoxItem>() is { } row) MarkRow(row, group, site.Index);
    }

    void DrawSelection()
    {
        var group = selection!;
        var indices = group.Selected.Rows;
        Batch Take() => group.Get(indices);
        var actions = Line(9, ButtonOf("Select all", () => SelectAll(group), "outline"));
        if (group == trackChoices && activeMix is { } mix)
            actions.Children.Add(ButtonOf("Remove", () => RemoveEntries(mix, indices), "outline"));
        actions.Children.Add(ButtonOf("Add to playlist", () => ChooseTargets(Take()), "major"));
        actions.Children.Add(ButtonOf(Glyph("M4 4 L16 16 M4 16 L16 4", 13), ClearSelection, "icon", "Clear selection"));
        var label = Line(14, Label("⠿"), Stack(2,
            Label($"{indices.Length:N0} {(indices.Length == 1 ? group.Kind[..^1] : group.Kind)} selected", 16, true),
            Label("Drag to a playlist or hold over Library", 13, false, "sub")));
        label.Background = Brushes.Transparent;
        label.Tag = new Site("", Take: Take);
        SelectionBar.Child = Pair(label, actions);
        SelectionBar.IsVisible = true;
        Mini.IsVisible = false;
        MarkVisible();
    }

    bool SelectionKey(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && (pressed != null || carrying != null)) { EndDrag(); return true; }
        if (e.Key == Key.Escape && selection != null) { ClearSelection(); return true; }
        if (e.Source is TextBox || SearchBox.IsKeyboardFocusWithin) return false;
        if (e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control && (selection ?? trackChoices) is { } group)
        { SelectAll(group); return true; }
        if (activeRows is not { SelectedIndex: >= 0 } list || trackChoices == null) return false;
        int index = list.SelectedIndex;
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
        { ToggleRow(trackChoices, index, false); return true; }
        if (activeMix == null || e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down)) return false;
        var selected = trackChoices.Selected;
        if (selected.Count > 0)
        {
            var rows = selected.Rows;
            MoveEntries(activeMix, selected, rows[0], e.Key == Key.Up ? rows[0] - 1 : rows[^1] + 1);
        }
        else MoveEntries(activeMix, selected, index, index + (e.Key == Key.Up ? -1 : 1));
        return true;
    }

    static IEnumerable<Control> Parents(Visual? visual)
    {
        for (var node = visual; node != null; node = node.GetVisualParent())
            if (node is Control control) yield return control;
    }

    void ConnectDrag()
    {
        foreach (var (key, button) in nav)
            button.Tag = new Site(key, () => Go(key == "Library" ? "Albums" : key), Picker: key == "Library");
        previousPage.Tag = new Site("Back", () => Travel(back, forward));
        nextPage.Tag = new Site("Forward", () => Travel(forward, back));
        dwell.Tick += (_, _) => TrackDrag(location, Environment.TickCount64, true);
        Frame.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (Overlay.IsVisible || !e.GetCurrentPoint(Frame).Properties.IsLeftButtonPressed) return;
            foreach (var control in Parents(e.Source as Visual))
            {
                if (control.Tag is Site { Take: not null } site)
                {
                    if (site.Group != null && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0)
                    {
                        ToggleRow(site.Group, site.Index, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                        e.Handled = true;
                        return;
                    }
                    pressed = site;
                    origin = e.GetPosition(Frame);
                    break;
                }
                if (control is Button or CheckBox or Slider) break;
            }
        }, RoutingStrategies.Tunnel);
        Frame.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (pressed == null) return;
            if (!e.GetCurrentPoint(Frame).Properties.IsLeftButtonPressed) { EndDrag(); return; }
            var point = e.GetPosition(Frame);
            if (carrying == null)
            {
                if (Math.Abs(point.X - origin.X) < 5 && Math.Abs(point.Y - origin.Y) < 5) return;
                var batch = pressed.Take!();
                if (batch.Tracks.Length == 0) { EndDrag(); return; }
                e.Pointer.Capture(Frame);
                pointer = e.Pointer;
                BeginDrag(batch);
            }
            TrackDrag(point, Environment.TickCount64);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Frame.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (carrying == null) { pressed = null; return; }
            var target = SiteAt(e.GetPosition(Frame))?.Tag as Site;
            Drop(target);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Frame.PointerCaptureLost += (_, e) => { if (e.Source == Frame && pointer != null) EndDrag(); };
        Deactivated += (_, _) => EndDrag();
    }

    void BeginDrag(Batch batch)
    {
        carrying = batch;
        DragLayer.IsVisible = true;
        dwell.Start();
    }

    Control? SiteAt(Point point) => Parents(Frame.InputHitTest(point) as Visual)
        .FirstOrDefault(c => c.IsEffectivelyEnabled && c.Tag is Site s &&
            (s.Label.Length > 0 || s.Order != null && s.Order == pressed?.Order ||
             s.QueueVersion != null && s.QueueVersion == pressed?.QueueVersion));

    void TrackDrag(Point point, long now, bool scroll = false)
    {
        if (carrying is not Batch batch) return;
        location = point;
        if (scroll)
        {
            var pane = Parents(Frame.InputHitTest(point) as Visual).OfType<ScrollViewer>().FirstOrDefault();
            if (pane != null && Frame.TranslatePoint(point, pane) is Point p)
            {
                double dy = p.Y < 23 ? -14 : p.Y > pane.Bounds.Height - 23 ? 14 : 0;
                if (dy != 0) pane.Offset += new Vector(0, dy);
            }
        }
        var control = SiteAt(point);
        var site = control?.Tag as Site;
        if (!ReferenceEquals(hover, site)) { hover = site; opened = false; hoverStart = now; }
        bool reorder = site?.Order != null && site.Order == pressed?.Order ||
            site?.QueueVersion != null && site.QueueVersion == pressed?.QueueVersion;
        bool accept = site?.Picker == true || site?.Create == true || (site?.Target != null && batch.Allows(site.Target));
        bool open = site?.Open != null && !opened && (site.Target == null || site.Target != activeMix);
        DragOutline.IsVisible = accept || open || reorder;
        DwellMark.IsVisible = open;
        if (control?.TranslatePoint(default, Frame) is Point at)
        {
            Canvas.SetLeft(DragOutline, at.X);
            Canvas.SetTop(DragOutline, at.Y + (reorder && site!.Index > pressed!.Index ? control.Bounds.Height : 0));
            DragOutline.Width = control.Bounds.Width;
            DragOutline.Height = reorder ? 2 : control.Bounds.Height;
            if (open)
            {
                Canvas.SetLeft(DwellMark, at.X);
                Canvas.SetTop(DwellMark, at.Y + control.Bounds.Height - 3);
                DwellMark.Width = control.Bounds.Width * Math.Clamp((now - hoverStart) / 1000d, 0, 1);
                if (now - hoverStart >= 1000) { opened = true; site!.Open!(); return; }
            }
        }
        DragCaption.Text = TrackCount(batch.Tracks.Length) + (reorder ? " · Move here" : accept ? " → " + site!.Label :
            open ? " · Hold to open " + site!.Label : " · Drag to a playlist");
        Canvas.SetLeft(DragBadge, Math.Clamp(point.X + 14, 0, Math.Max(0, Frame.Bounds.Width - DragBadge.Bounds.Width - 4)));
        Canvas.SetTop(DragBadge, point.Y + 74 > Frame.Bounds.Height ? point.Y - 50 : point.Y + 18);
    }

    void Drop(Site? target)
    {
        var source = pressed;
        var batch = carrying;
        EndDrag();
        if (batch == null || target == null) return;
        if (target.QueueVersion == player.Revision && source?.QueueVersion == player.Revision)
        {
            if (target.Index != source.Index) Run(() => player.Move(source.Index, target.Index - source.Index));
        }
        else if (target.Order is Mix mix && source?.Order == mix)
            MoveEntries(mix, source.Group!.Selected, source.Index, target.Index);
        else if (target.Create) SaveList(batch.Tracks);
        else if (target.Picker) ChooseTargets(batch);
        else if (target.Target is Mix destination && batch.Allows(destination)) CopyTo(batch, [destination]);
    }

    void EndDrag()
    {
        dwell.Stop();
        pressed = hover = null;
        carrying = null;
        DragLayer.IsVisible = false;
        var captured = pointer;
        pointer = null;
        if (captured?.Captured == Frame) captured.Capture(null);
    }
}
