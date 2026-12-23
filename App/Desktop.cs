namespace Opal;

internal partial class Shell
{
    // All measurements below the frame use design units. WPF applies monitor DPI separately.
    const int DefaultScale = 75;
    int scalePercent;
    void SetScale(int percent, bool save = true)
    {
        percent = Math.Clamp(percent, 70, 100);
        if (scalePercent == percent)
            return;
        scalePercent = percent;
        double factor = percent / 100d;
        frame.LayoutTransform = new ScaleTransform(factor, factor);
        chrome.CaptionHeight = header.Height * factor - chrome.ResizeBorderThickness.Top;
        if (save)
        {
            db.Put("uiScale", percent);
            // Even when the body is at its maximum width the percentage label must update.
            resize.Stop();
            resize.Start();
        }
    }
    FrameworkElement ScaleControls()
    {
        var less = ActionButton("−", () => SetScale(scalePercent - 5));
        var more = ActionButton("+", () => SetScale(scalePercent + 5));
        less.IsEnabled = scalePercent > 70;
        more.IsEnabled = scalePercent < 100;
        less.ToolTip = "Zoom out (Ctrl+−)";
        more.ToolTip = "Zoom in (Ctrl++)";
        System.Windows.Automation.AutomationProperties.SetName(less, "Zoom out");
        System.Windows.Automation.AutomationProperties.SetName(more, "Zoom in");
        var label = Center(T(scalePercent + "%", 18, 500));
        label.TextAlignment = TextAlignment.Center;
        label.Width = 86;
        return H(less, label, more, Gap(12), ActionButton("Reset", () => SetScale(DefaultScale)));
    }

    const int DefaultScrollSpeed = 120, MinScrollSpeed = 50, MaxScrollSpeed = 200;
    int scrollSpeed;
    void ScrollWheel(object sender, MouseWheelEventArgs e)
    {
        // Preserve native handling at 100%, including Windows page-at-a-time scrolling.
        int lines = SystemParameters.WheelScrollLines;
        if (scrollSpeed == 100 || lines <= 0 || e.Delta == 0) return;

        // Use the innermost scrollable pane. SongList uses pixel scrolling too.
        for (var node = e.OriginalSource as Visual; node != null; node = VisualTreeHelper.GetParent(node) as Visual)
        {
            if (node is not ScrollViewer viewer || viewer.ScrollableHeight <= 0 ||
                viewer.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) continue;
            const double lineHeight = 16; // WPF physical scrolling, in device-independent units
            double distance = e.Delta / (double)Mouse.MouseWheelDeltaForOneLine * lines * lineHeight * scrollSpeed / 100;
            double target = Math.Clamp(viewer.VerticalOffset - distance, 0, viewer.ScrollableHeight);
            if (target == viewer.VerticalOffset) continue;
            viewer.ScrollToVerticalOffset(target);
            e.Handled = true;
            return;
        }
    }

    FrameworkElement ScrollSpeedControls()
    {
        var label = Center(T("", 18, 500));
        label.Width = 86;
        label.TextAlignment = TextAlignment.Center;
        Button less = null!, more = null!;
        less = ActionButton("−", () => Change(scrollSpeed - 10));
        more = ActionButton("+", () => Change(scrollSpeed + 10));
        var reset = ActionButton("Reset", () => Change(DefaultScrollSpeed));
        less.ToolTip = "Scroll slower";
        more.ToolTip = "Scroll faster";
        reset.ToolTip = "Reset scroll speed";
        foreach (var button in new[] { less, more, reset })
            System.Windows.Automation.AutomationProperties.SetName(button, (string)button.ToolTip);

        void Change(int percent)
        {
            scrollSpeed = Math.Clamp(percent, MinScrollSpeed, MaxScrollSpeed);
            db.Put("scrollSpeed", scrollSpeed);
            Update();
        }
        void Update()
        {
            label.Text = scrollSpeed + "%";
            less.IsEnabled = scrollSpeed > MinScrollSpeed;
            more.IsEnabled = scrollSpeed < MaxScrollSpeed;
        }
        Update();
        return H(less, label, more, Gap(12), reset);
    }

    static Button GlyphButton(string label, string path, Action action, double size = 26, double hitSize = 46, double stroke = 2)
    {
        var glyph = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(path), Width = size, Height = size,
            StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
        };
        var button = Btn(glyph, action, label, hitSize, hitSize);
        glyph.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
        StyleToggle(button, false);
        return button;
    }
    static Button CaptionButton(string label, string path, Action action, bool close = false)
    {
        var button = GlyphButton(label, path, action, 18, HeaderHeight, 1.4);
        button.Style = (Style)Application.Current.FindResource(close ? "WindowClose" : "WindowAction");
        return button;
    }
    Button HistoryButton(bool next)
    {
        var button = GlyphButton(next ? "Forward (Alt+Right)" : "Back (Alt+Left)",
            next ? "M2,13 H24 M15,4 L24,13 15,22" : "M24,13 H2 M11,4 L2,13 11,22",
            () => Go(next ? 1 : -1), hitSize: 44);
        StyleToggle(button, true);
        button.IsEnabled = false;
        return button;
    }
    void ConnectNavigation()
    {
        scrollSpeed = Math.Clamp(db.Get("scrollSpeed", DefaultScrollSpeed), MinScrollSpeed, MaxScrollSpeed);
        PreviewMouseWheel += ScrollWheel;
        CommandBindings.Add(new CommandBinding(NavigationCommands.BrowseBack,
            (_, e) => { Go(-1); e.Handled = true; },
            (_, e) => { e.CanExecute = overlay == null && back.Count > 0; e.Handled = true; }));
        CommandBindings.Add(new CommandBinding(NavigationCommands.BrowseForward,
            (_, e) => { Go(1); e.Handled = true; },
            (_, e) => { e.CanExecute = overlay == null && forward.Count > 0; e.Handled = true; }));
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2))
                return;
            e.Handled = true;
            if (overlay == null)
                Go(e.ChangedButton == MouseButton.XButton1 ? -1 : 1);
        };
        PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2)
                e.Handled = true;
        };
    }
    bool DesktopShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.BrowserBack || (modifiers == ModifierKeys.Alt && key == Key.Left))
            Go(-1);
        else if (key == Key.BrowserForward || (modifiers == ModifierKeys.Alt && key == Key.Right))
            Go(1);
        else if (modifiers == ModifierKeys.Control && key is Key.OemPlus or Key.Add)
            SetScale(scalePercent + 5);
        else if (modifiers == ModifierKeys.Control && key is Key.OemMinus or Key.Subtract)
            SetScale(scalePercent - 5);
        else if (modifiers == ModifierKeys.Control && key is Key.D0 or Key.NumPad0)
            SetScale(DefaultScale);
        else
            return false;
        return true;
    }
}
