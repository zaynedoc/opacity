namespace Opal;

internal partial class Shell
{
    // The frame survives navigation. Snapshot the tracks before replacing the source view.
    sealed class DragSite
    {
        internal Func<Transfer>? Take;
        internal Choices? Group;
        internal int Index;
        internal bool Reorder;
        internal string Label = "";
        internal Action? Open;
        internal Mix? Playlist;
        internal Action<Transfer>? Drop;
    }

    static DragSite Site(FrameworkElement element) =>
        element.Tag as DragSite ?? (DragSite)(element.Tag = new DragSite());

    static T DragFrom<T>(T element, Func<Transfer> take, Choices? group = null, int index = 0, bool reorder = false)
        where T : FrameworkElement
    {
        var site = Site(element);
        site.Take = take;
        site.Group = group;
        site.Index = index;
        site.Reorder = reorder;
        return element;
    }

    static T HoverPage<T>(T element, string label, Action? open, Action<Transfer>? drop = null)
        where T : FrameworkElement
    {
        var site = Site(element);
        site.Label = label;
        site.Open = open;
        site.Drop = drop;
        return element;
    }

    T PlaylistTarget<T>(T element, Mix mix, bool browse = true) where T : FrameworkElement
    {
        Site(element).Playlist = mix;
        return HoverPage(element, mix.Name, browse ? () => OpenPlaylistDuringDrag(mix) : null,
            batch => CopyTo(batch, [mix]));
    }

    void OpenPlaylistDuringDrag(Mix mix)
    {
        if (page == "Playlists" && CurrentMix == mix) return;
        double offset = playlistScroll?.VerticalOffset ?? 0;
        Navigate("Playlists", mix.Name);
        playlistScroll?.ScrollToVerticalOffset(offset);
    }

    sealed record DragPress(Point Point, DragSite Site, SongList? Reorder);
    DragPress? dragStart;
    Transfer? carrying;
    readonly DispatcherTimer dragTimer = new() { Interval = TimeSpan.FromMilliseconds(35) };
    readonly Canvas dragLayer = new() { IsHitTestVisible = false, ClipToBounds = true };
    readonly Border dragOutline = new() { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8) };
    readonly TextBlock dragCaption = T("", 16, 600);
    readonly Border dwellLine = Box(null, Accent, 1, 0, 3);
    Border dragBadge = null!;
    ScrollViewer? playlistScroll;
    DragSite? overSite;
    long hoverStart;
    bool opened;

    static IEnumerable<FrameworkElement> Ancestors(DependencyObject? node)
    {
        while (node is Visual)
        {
            if (node is FrameworkElement element) yield return element;
            node = VisualTreeHelper.GetParent(node);
        }
    }

    void ConnectTransfers()
    {
        HoverPage(homeButton, "Home", () => Navigate("Home"));
        HoverPage(libraryButton, "Library", () => Navigate("Albums"), ChooseTargets);
        HoverPage(backButton, "Back", () => Go(-1));
        HoverPage(forwardButton, "Forward", () => Go(1));
        HoverPage(statsButton, "Listening stats", () => Navigate("Stats"));
        HoverPage(settingsButton, "Settings", () => Navigate("Settings"));
        dragOutline.BorderBrush = BrushOf(Accent);
        dragBadge = Box(Pad(dragCaption, 15, 10), "Dialog", 10);
        dragBadge.MaxWidth = 360;
        dragBadge.BorderThickness = new Thickness(1);
        dragBadge.BorderBrush = BrushOf(Line);
        dragLayer.Children.Add(dragOutline);
        dragLayer.Children.Add(dwellLine);
        dragLayer.Children.Add(dragBadge);
        Grid.SetRowSpan(dragLayer, 2);

        // Capture drives the same transfer methods with synthetic coordinates and a
        // controlled clock. Layout can raise real MouseMove events with no button down.
        if (Diagnostic && args.Contains("--capture")) return;

        frame.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (ArmTransfer(e.GetPosition(frame), Keyboard.Modifiers)) e.Handled = true;
        };
        frame.PreviewMouseMove += (_, e) =>
        {
            if (carrying == null && dragStart == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndTransfer(); return; }
            MoveTransfer(e.GetPosition(frame));
            if (carrying != null) e.Handled = true;
        };
        frame.PreviewMouseLeftButtonUp += (_, e) =>
        {
            dragStart = null;
            if (carrying == null) return;
            e.Handled = true;
            DropTransfer(e.GetPosition(frame));
        };
        frame.LostMouseCapture += (_, e) => { if (e.OriginalSource == frame) EndTransfer(); };
        Deactivated += (_, _) => EndTransfer();
        dragTimer.Tick += (_, _) =>
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed || !frame.IsMouseCaptured) { EndTransfer(); return; }
            TrackTransfer(Mouse.GetPosition(frame), true);
        };
    }

    bool ArmTransfer(Point point, ModifierKeys modifiers)
    {
        dragStart = null;
        if (overlay != null || editing != null || carrying != null) return false;
        bool onCheck = false;
        foreach (var element in Ancestors(frame.InputHitTest(point) as DependencyObject))
        {
            if (element.Name == "RowOptions") return false;
            if (element is PickButton) onCheck = true;
            if (element.Tag is not DragSite { Take: not null } site) continue;
            if (!onCheck && site.Group != null && (modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0)
            {
                SelectRows(site.Group, site.Index);
                return true;
            }
            var list = site.Reorder && !onCheck ? Ancestors(element).OfType<SongList>().FirstOrDefault() : null;
            dragStart = new(point, site, list);
            break;
        }
        return false;
    }

    void MoveTransfer(Point point)
    {
        if (carrying == null && dragStart is DragPress press)
        {
            var distance = point - press.Point;
            if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (press.Reorder is SongList list && list.IsVisible)
            {
                var local = frame.TranslatePoint(point, list);
                if (local.X >= 0 && local.X <= list.ActualWidth && local.Y >= 0 && local.Y <= list.ActualHeight)
                    return;
                list.CancelDrag();
            }
            BeginTransfer(press.Site.Take!());
        }
        if (carrying != null) TrackTransfer(point);
    }

    void BeginTransfer(Transfer batch)
    {
        dragStart = null;
        if (batch.Tracks.Length == 0 || !frame.CaptureMouse()) return;
        dragTimer.Start();
        ShowTransfer(batch);
    }

    void ShowTransfer(Transfer batch)
    {
        carrying = batch;
        frame.Cursor = HandCursors.Grabbing;
        frame.ForceCursor = true;
        frame.Children.Add(dragLayer);
    }

    FrameworkElement? TargetAt(Point point)
    {
        if (point.X < 0 || point.Y < 0 || point.X >= frame.ActualWidth || point.Y >= frame.ActualHeight) return null;
        return Ancestors(frame.InputHitTest(point) as DependencyObject)
            .FirstOrDefault(x => x.IsEnabled && x.Tag is DragSite { Label.Length: > 0 });
    }

    void TrackTransfer(Point point, bool tick = false, long? timestamp = null)
    {
        if (carrying is not Transfer batch) return;
        if (tick && playlistScroll is { IsVisible: true } pane)
        {
            var p = frame.TranslatePoint(point, pane);
            if (p.X >= 0 && p.X < pane.ActualWidth && p.Y >= 0 && p.Y < pane.ActualHeight)
            {
                double delta = p.Y < 22 ? -14 : p.Y > pane.ActualHeight - 22 ? 14 : 0;
                if (delta != 0) pane.ScrollToVerticalOffset(pane.VerticalOffset + delta);
            }
        }
        var element = TargetAt(point);
        var site = element?.Tag as DragSite;
        long now = timestamp ?? Environment.TickCount64;
        if (site != overSite)
        {
            overSite = site;
            hoverStart = now;
            opened = false;
        }
        bool accepts = site?.Drop != null && (site.Playlist == null || batch.CanAddTo(site.Playlist));
        bool canOpen = !opened && site?.Open != null &&
            (site.Playlist == null || page != "Playlists" || CurrentMix != site.Playlist);
        dragOutline.Visibility = accepts || canOpen ? Visibility.Visible : Visibility.Hidden;
        dwellLine.Visibility = canOpen ? Visibility.Visible : Visibility.Hidden;
        if (element != null)
        {
            var origin = element.TranslatePoint(new Point(), frame);
            Canvas.SetLeft(dragOutline, origin.X);
            Canvas.SetTop(dragOutline, origin.Y);
            dragOutline.Width = element.ActualWidth;
            dragOutline.Height = element.ActualHeight;
            if (canOpen)
            {
                double elapsed = (now - hoverStart) / 1000d;
                Canvas.SetLeft(dwellLine, origin.X);
                Canvas.SetTop(dwellLine, origin.Y + element.ActualHeight - 3);
                dwellLine.Width = element.ActualWidth * Math.Min(elapsed, 1);
                if (elapsed >= 1)
                {
                    opened = true;
                    site!.Open!();
                    return;
                }
            }
        }
        string hint = accepts ? " → " + site!.Label : canOpen ? " · Hold to open " + site!.Label :
            site?.Playlist != null ? " · Source playlist" : " · Drag to a playlist";
        dragCaption.Text = batch.Label + hint;
        dragBadge.Measure(new Size(360, double.PositiveInfinity));
        var size = dragBadge.DesiredSize;
        Canvas.SetLeft(dragBadge, Math.Clamp(point.X + 16, 0, Math.Max(0, frame.ActualWidth - size.Width)));
        Canvas.SetTop(dragBadge, point.Y + size.Height + 26 > frame.ActualHeight ? point.Y - size.Height - 12 : point.Y + 18);
    }

    void DropTransfer(Point point)
    {
        var batch = carrying;
        var site = TargetAt(point)?.Tag as DragSite;
        EndTransfer();
        if (batch != null && site?.Drop != null && (site.Playlist == null || batch.CanAddTo(site.Playlist)))
            site.Drop(batch);
    }

    void EndTransfer()
    {
        dragStart = null;
        if (carrying == null) return;
        carrying = null;
        overSite = null;
        dragTimer.Stop();
        frame.Children.Remove(dragLayer);
        frame.ClearValue(CursorProperty);
        frame.ClearValue(ForceCursorProperty);
        if (frame.IsMouseCaptured) frame.ReleaseMouseCapture();
        if (visit is { Deferred: true } current) Dispatch(() => NotifyUnavailable(current));
    }
}
