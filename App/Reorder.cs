namespace Opal;

// A drag belongs to the list, not to a row that may scroll out of view and be recycled.
internal sealed partial class SongList
{
    Action<int, int>? reorder;
    int sourceIndex = -1, destinationIndex = -1;
    double pressY;
    bool dragging;
    Border? insertion, highlight;
    DispatcherTimer? edgeScroll;

    internal void EnableReorder(Action<int, int> move)
    {
        reorder = move;
        edgeScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        edgeScroll.Tick += (_, _) =>
        {
            if (!IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed)
            {
                CancelDrag();
                return;
            }
            ScrollEdge(Mouse.GetPosition(this));
        };
        Unloaded += (_, _) => CancelDrag();
        LostMouseCapture += (_, e) => { if (e.OriginalSource == this) CancelDrag(); };
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            var point = e.GetPosition(this);
            if (!Arm(point, out bool onButton)) return;
            // A title still plays on an ordinary click. The grip captures immediately.
            if (!onButton)
            {
                Focus();
                if (!CaptureMouse()) CancelDrag();
                e.Handled = true;
            }
        };
        PreviewMouseMove += (_, e) =>
        {
            if (sourceIndex < 0) return;
            if (e.LeftButton != MouseButtonState.Pressed) { CancelDrag(); return; }
            var point = e.GetPosition(this);
            if (!dragging && Math.Abs(point.Y - pressY) < SystemParameters.MinimumVerticalDragDistance) return;
            if (!IsMouseCaptured && !CaptureMouse()) { CancelDrag(); return; }
            dragging = true;
            BeginGrab();
            edgeScroll.Start();
            Indicate(point);
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (sourceIndex < 0) return;
            if (dragging)
            {
                e.Handled = true;
                DropAt(e.GetPosition(this));
            }
            else CancelDrag();
        };
    }

    internal bool Arm(Point point, out bool onButton)
    {
        if (sourceIndex >= 0) CancelDrag();
        onButton = false;
        bool onGrip = false;
        var node = InputHitTest(point) as DependencyObject;
        while (node != null && node != this)
        {
            if (node is Border { Name: "ReorderGrip" }) onGrip = true;
            if (node is Button button)
            {
                if (button.Name is "RowOptions" or "RowSelect") return false;
                onButton = !onGrip;
            }
            if (node is ListBoxItem row)
            {
                sourceIndex = ItemContainerGenerator.IndexFromContainer(row);
                pressY = point.Y;
                if (!onButton && sourceIndex >= 0) BeginGrab();
                return sourceIndex >= 0;
            }
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    void BeginGrab()
    {
        if (highlight != null) return;
        Cursor = HandCursors.Grabbing;
        ForceCursor = true;
        highlight = new Border
        {
            Name = "DragSourceHighlight", IsHitTestVisible = false,
            Background = BrushOf("#303F83DF"), BorderBrush = BrushOf("DragBorder"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8)
        };
        if (ItemContainerGenerator.ContainerFromIndex(sourceIndex) is ListBoxItem { Content: Grid grid })
            HighlightSource(grid);
    }

    // A scrolled-off source can return in a new, recycled container.
    void HighlightSource(Grid grid)
    {
        if (highlight == null) return;
        if (highlight.Parent is Grid previous) previous.Children.Remove(highlight);
        Grid.SetColumnSpan(highlight, Math.Max(1, grid.ColumnDefinitions.Count));
        grid.Children.Add(highlight);
    }

    ScrollViewer? Viewport => GetTemplateChild("PART_ScrollViewer") as ScrollViewer
        ?? Shell.Descendants<ScrollViewer>(this).FirstOrDefault();

    internal void ScrollEdge(Point point)
    {
        if (point.X < 0 || point.X > ActualWidth || Viewport is not {} viewer) return;
        double step = point.Y < 32 ? -19 : point.Y > ActualHeight - 32 ? 19 : 0;
        if (step == 0) return;
        viewer.ScrollToVerticalOffset(viewer.VerticalOffset + step);
        UpdateLayout();
        Indicate(point);
    }

    internal void Indicate(Point point)
    {
        ClearIndicator();
        if (sourceIndex < 0 || point.X < 0 || point.X > ActualWidth || point.Y < 0 || point.Y > ActualHeight) return;
        // Hit test the row at the pointer height even when mouse capture belongs to this list.
        var hit = InputHitTest(new Point(ActualWidth / 2, point.Y)) as DependencyObject;
        var row = hit == null ? null : ContainerFromElement(this, hit) as ListBoxItem;
        if (row == null && ItemContainerGenerator.ContainerFromIndex(Items.Count - 1) is ListBoxItem last &&
            point.Y >= last.TranslatePoint(new Point(), this).Y + last.ActualHeight)
            row = last;
        if (row?.Content is not Grid grid) return;
        int index = ItemContainerGenerator.IndexFromContainer(row);
        if (index < 0 || index == sourceIndex) return;
        destinationIndex = index;
        insertion = new Border
        {
            Height = 3, Background = BrushOf(Accent), CornerRadius = new CornerRadius(2),
            IsHitTestVisible = false,
            VerticalAlignment = index > sourceIndex ? VerticalAlignment.Bottom : VerticalAlignment.Top
        };
        Grid.SetColumnSpan(insertion, Math.Max(1, grid.ColumnDefinitions.Count));
        grid.Children.Add(insertion);
    }

    void ClearIndicator()
    {
        if (insertion?.Parent is Grid parent) parent.Children.Remove(insertion);
        insertion = null;
        destinationIndex = -1;
    }

    internal void CancelDrag()
    {
        edgeScroll?.Stop();
        ClearIndicator();
        dragging = false;
        sourceIndex = -1;
        if (highlight?.Parent is Grid grid) grid.Children.Remove(highlight);
        highlight = null;
        ClearValue(ForceCursorProperty);
        ClearValue(CursorProperty);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    internal void DropAt(Point point)
    {
        Indicate(point);
        int from = sourceIndex, to = destinationIndex;
        CancelDrag();
        if (from >= 0 && to >= 0 && IsVisible) reorder?.Invoke(from, to);
    }
}

internal partial class Shell
{
    static FrameworkElement Grip()
    {
        var grip = Box(Glyph(36, Muted), "#00000000", 0);
        grip.Name = "ReorderGrip";
        grip.Cursor = Cursors.Hand;
        grip.ToolTip = "Drag to reorder";
        return grip;
    }

    void PreserveOrderScroll(Action move)
    {
        var viewer = Descendants<SongList>(host).SelectMany(Descendants<ScrollViewer>).FirstOrDefault();
        double offset = viewer?.VerticalOffset ?? 0;
        move();
        if (offset <= 0) return;
        host.UpdateLayout();
        var nextViewer = Descendants<SongList>(host).SelectMany(Descendants<ScrollViewer>).FirstOrDefault();
        nextViewer?.ScrollToVerticalOffset(offset);
    }
}
