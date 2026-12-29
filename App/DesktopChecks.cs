using System.Windows.Controls.Primitives;
using System.Windows.Shell;
namespace Opal;

internal partial class Shell
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MonitorRect { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public MonitorRect Monitor, Work; public uint Flags; }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    // Called only for --capture with an explicit test profile. No audio or global input.
    void DesktopChecks(string log)
    {
        void Check(bool condition, string name)
        {
            if (!condition)
                throw new InvalidOperationException(name);
            File.AppendAllText(log, "PASS " + name + "\n");
        }
        void Click(Button button)
        {
            if (!button.IsEnabled)
                throw new InvalidOperationException("Disabled " + button.ToolTip);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
            UpdateLayout();
        }
        void SideButton(MouseButton side)
        {
            var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, side)
            {
                RoutedEvent = Mouse.PreviewMouseDownEvent
            };
            host.RaiseEvent(e);
            UpdateLayout();
        }
        bool Hit(Button button)
        {
            Point center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), this);
            var current = InputHitTest(center) as DependencyObject;
            while (current != null && current != button)
                current = VisualTreeHelper.GetParent(current);
            return current == button && WindowChrome.GetIsHitTestVisibleInChrome(button);
        }

        UpdateLayout();
        Check(!backButton.IsEnabled && !forwardButton.IsEnabled && page == "Home", "initial history disabled");
        Button HeaderButton(string label) => Descendants<Button>(header).Single(b => b.ToolTip as string == label);
        var home = HeaderButton("Home");
        var library = HeaderButton("Library");
        var stats = HeaderButton("Listening stats");
        var settings = HeaderButton("Settings");
        var rip = HeaderButton("Rip CD");
        Check(rip.Parent == settings.Parent && rip.Opacity == .4 && rip.Style == settings.Style &&
            System.Windows.Automation.AutomationProperties.GetName(rip) == "Rip CD" && !Descendants<TextBlock>(rip).Any(),
            "Rip CD is a labeled, icon-only action beside Settings");
        var close = HeaderButton("Close");
        var maximize = HeaderButton("Maximize");
        static bool Active(Button b) => b.Opacity == 1 && b.Foreground is SolidColorBrush brush && brush.Color == BrushOf(ActiveInk).Color;
        Check(Active(home) && library.Opacity == .4 && settings.Opacity == .4 && backButton.Opacity == .4,
            "Home active and unavailable actions muted");
        Check(new[] { home, library, stats, settings, rip }.All(b => b.Content is FrameworkElement { Width: 26, Height: 26 }
            && b.Width == 46 && b.Height == 46), "equal navigation icons and targets");
        Click(library);
        Check(page == "Albums" && Hit(backButton) && !forwardButton.IsEnabled, "Library and clickable Back");
        Check(Active(library) && Active(backButton) && home.Opacity == .4 && settings.Opacity == .4, "Library active and Back available");
        Click(backButton);
        Check(page == "Home" && !backButton.IsEnabled && Hit(forwardButton), "Back and clickable Forward");
        Click(forwardButton);
        Check(page == "Albums" && !forwardButton.IsEnabled, "Forward");
        SideButton(MouseButton.XButton1);
        Check(page == "Home" && forwardButton.IsEnabled, "mouse XButton1");
        SideButton(MouseButton.XButton2);
        Check(page == "Albums" && backButton.IsEnabled, "mouse XButton2");
        DesktopShortcut(Key.Left, ModifierKeys.Alt);
        Check(page == "Home", "Alt+Left");
        DesktopShortcut(Key.Right, ModifierKeys.Alt);
        Check(page == "Albums", "Alt+Right");
        NavigationCommands.BrowseBack.Execute(null, this);
        Check(page == "Home", "browser command");
        search.Text = query = "Eve";
        typing.Stop();
        Navigate("Search");
        Check(searchIcon.Opacity == 1 && library.Opacity == .4, "search results highlight search");
        Click(settings);
        Check(Active(settings) && home.Opacity == .4 && library.Opacity == .4 && searchIcon.Opacity == .4,
            "Settings active and search cleared");
        Check(Descendants<TextBlock>(host).Any(t => t.Text == "Edit layout") &&
            !Descendants<TextBlock>(header).Any(t => t.Text is "Library" or "Edit layout" or "Edit Layout"),
            "Edit layout in Settings only");
        Click(backButton);
        Check(page == "Search" && search.Text == "Eve" && forwardButton.IsEnabled, "search restored");
        Click(home);
        Check(page == "Home" && search.Text == "" && !typing.IsEnabled && !forwardButton.IsEnabled,
            "Home clears search and future history");
        Click(home);
        Click(backButton);
        Check(page == "Search" && search.Text == "Eve", "Home adds one history entry and preserves the search");
        Navigate("Tracks");
        Check(!forwardButton.IsEnabled && !typing.IsEnabled, "new route discards future history");
        int initial = scalePercent;
        double initialWidth = Width;
        Width = MinWidth;
        for (int percent = 70; percent <= 100; percent += 5)
        {
            SetScale(percent, save: false);
            UpdateLayout();
            var middle = (Grid)header.Children[1];
            var box = (Border)middle.Children[2];
            double X(FrameworkElement element) => element.TranslatePoint(new Point(), header).X;
            Check(new[] { home, library, stats, settings, rip, backButton, forwardButton }.All(b =>
                b.Content is System.Windows.Shapes.Path { StrokeThickness: 2, Width: 26, Height: 26, Stretch: Stretch.None }),
                $"uniform navigation stroke at {percent}%");
            var house = (System.Windows.Shapes.Path)home.Content;
            var stroke = new Pen(house.Stroke, house.StrokeThickness)
            {
                StartLineCap = house.StrokeStartLineCap, EndLineCap = house.StrokeEndLineCap, LineJoin = house.StrokeLineJoin
            };
            var homeCorner = house.TranslatePoint(house.Data.GetRenderBounds(stroke).TopLeft, header);
            Check(Math.Abs(homeCorner.X - homeCorner.Y) < 1, $"equal Home margins at {percent}%");
            var glyph = (FrameworkElement)close.Content;
            Point corner = glyph.TranslatePoint(new Point(glyph.ActualWidth, 0), header);
            Check(X(home) < X(library) && X(library) < X(stats) && X(stats) < X(settings) && Math.Abs(X(rip) - X(settings) - (X(settings) - X(stats))) < 1.5
                && X(rip) + rip.ActualWidth < X(backButton)
                && X(backButton) < X(forwardButton) && X(forwardButton) + forwardButton.ActualWidth < X(box)
                && X(box) + box.ActualWidth < X((FrameworkElement)header.Children[2]) && search.ActualWidth > 250
                && Hit(backButton) && Hit(home) && Hit(library) && Hit(stats) && Hit(settings) && Hit(rip) && Hit(close) && Hit(maximize),
                $"minimum-width header at {percent}%");
            Check(Math.Abs(header.ActualWidth - corner.X - corner.Y) < 2 && close.ActualHeight == close.ActualWidth,
                $"equal Close margins at {percent}%");
        }
        Width = initialWidth;
        SetScale(initial, save: false);
        UpdateLayout();
        var root = (Grid)Content;
        var outline = root.Children.OfType<Border>().Single();
        Check(!outline.IsHitTestVisible && outline.ActualWidth == root.ActualWidth && outline.ActualHeight == root.ActualHeight &&
            Math.Abs(outline.BorderThickness.Left * VisualTreeHelper.GetDpi(this).DpiScaleX - 1) < .01,
            "one-pixel window outline covers the frame without intercepting input");
        var maximizeIcon = ((System.Windows.Shapes.Path)maximize.Content).Data.ToString();
        Click(maximize);
        var monitor = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, 2), ref monitor))
            throw new InvalidOperationException("Could not inspect the window monitor.");
        var workArea = monitor.Work;
        var screenCorner = header.PointFromScreen(new Point(workArea.Right - 1, workArea.Top + 1));
        var cornerHit = header.InputHitTest(screenCorner) as DependencyObject;
        Check(!outline.IsVisible, "window outline hidden when maximized");
        Check(WindowState == WindowState.Maximized && HeaderButton("Restore") == maximize
            && ((System.Windows.Shapes.Path)maximize.Content).Data.ToString() != maximizeIcon
            && cornerHit != null && (cornerHit == close || close.IsAncestorOf(cornerHit)), "maximized corner targets Close with Restore icon");
        Click(maximize);
        Check(outline.IsVisible, "window outline restored");
        Check(WindowState == WindowState.Normal && HeaderButton("Maximize") == maximize &&
            ((System.Windows.Shapes.Path)maximize.Content).Data.ToString() == maximizeIcon, "normal window restores Maximize icon");

        void CheckWheel(ScrollViewer viewer, string name)
        {
            if (SystemParameters.WheelScrollLines <= 0 || viewer.ScrollableHeight < SystemParameters.WheelScrollLines * 24)
                return;
            var target = Descendants<ScrollContentPresenter>(viewer).First();
            double Wheel(int delta)
            {
                var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
                    { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                target.RaiseEvent(args);
                if (!args.Handled)
                {
                    args.RoutedEvent = Mouse.MouseWheelEvent;
                    target.RaiseEvent(args);
                }
                UpdateLayout();
                return viewer.VerticalOffset;
            }
            int saved = scrollSpeed;
            scrollSpeed = 100;
            double originalStep = Wheel(-120);
            viewer.ScrollToTop();
            UpdateLayout();
            scrollSpeed = DefaultScrollSpeed;
            double faster = Wheel(-120);
            Check(originalStep > 0 && Math.Abs(faster - originalStep * 1.2) <= 1,
                $"{name} wheel speed {originalStep:0.##} to {faster:0.##}");
            Check(Math.Abs(Wheel(60) - faster / 2) <= 1 && Wheel(120) == 0, name + " partial wheel and upper bound");
            scrollSpeed = saved;
        }
        Navigate("Settings");
        UpdateLayout();
        var settingsScroll = Descendants<ScrollViewer>(host).First(v => v.Content is StackPanel);
        CheckWheel(settingsScroll, "Settings");
        Button SpeedButton(string tip) => Descendants<Button>(host).Single(b => b.ToolTip as string == tip);
        int savedSpeed = scrollSpeed;
        Click(SpeedButton("Reset scroll speed"));
        Click(SpeedButton("Scroll faster"));
        Check(scrollSpeed == 130 && db.Get("scrollSpeed", 0) == 130, "scroll speed changes and persists");
        Click(SpeedButton("Scroll slower"));
        Check(scrollSpeed == 120, "scroll speed decreases");
        scrollSpeed = savedSpeed;
        db.Put("scrollSpeed", savedSpeed);

        var originalTheme = themeMode;
        var savedLayout = homeLayout;
        Button Named(DependencyObject root, string name) => Descendants<Button>(root).Single(b =>
            System.Windows.Automation.AutomationProperties.GetName(b) == name);
        try
        {
            Click(Named(host, "Light theme"));
            Check(Light && db.Get("theme", "") == "Light" && Active(settings) &&
                ((SolidColorBrush)Background).Color.R > 220 && ((SolidColorBrush)search.Foreground).Color.R < 50,
                "light theme updates existing chrome, search and saved preference");
            Click(Named(host, "Follow Windows app mode"));
            Check(Light == WindowsLight() && db.Get("theme", "") == "System", "System follows Windows app mode");
            Click(Named(host, "Dark theme"));
            Check(!Light && Active(settings) && ((SolidColorBrush)Background).Color.R < 40, "dark theme restored");
            Click(Named(host, "Edit layout"));
            Click(Named(overlay!, "Reset layout"));
            Click(Named(overlay!, "Move Top Albums up"));
            Click(Named(overlay!, "Show Recents"));
            Click(Named(overlay!, "Save layout"));
            Check(page == "Home" && HomeLayout.Read(db).Visible.SequenceEqual(["Albums", "Artists", "Tracks"]) &&
                !Descendants<TextBlock>(host).Any(t => t.Text == "Recents"), "hidden and reordered Home sections persist");
            Navigate("Settings");
            UpdateLayout();
            Click(Named(host, "Edit layout"));
            Click(Named(overlay!, "Reset layout"));
            Click(Named(overlay!, "Cancel"));
            Check(!homeLayout.Visible.Contains("Recents"), "cancel discards layout edits");
            Click(Named(host, "Edit layout"));
            Click(Named(overlay!, "Reset layout"));
            Click(Named(overlay!, "Save layout"));
            Check(homeLayout.Visible.SequenceEqual(HomeLayout.Default.Order), "reset Home layout");
        }
        finally
        {
            homeLayout = savedLayout;
            db.Put("homeLayout", savedLayout);
            themeMode = originalTheme;
            db.Put("theme", originalTheme);
            SetAppearance(UsesLightTheme());
            Navigate("Settings");
            UpdateLayout();
        }
        var menu = PlaybackMenu(Descendants<Button>(host).Single(b => b.ToolTip as string == "Playback options"));
        menu.Measure(new Size(500, 500));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        Check(Descendants<MenuItem>(menu).Count() == 5 && Descendants<TextBlock>(menu).Any(),
            "popup items use the custom template");
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth), (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(menu);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(Program.Root, "Menu.png")))
            png.Save(stream);

        var addCurrent = (MenuItem)menu.Items[0];
        Check(addCurrent.IsEnabled == (song != null), "current song playlist action availability");
        if (songs.Count == 0)
            return;
        var currentSong = song!;
        addCurrent.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(overlay != null && Descendants<TextBlock>(overlay).Any(t => t.Text == currentSong.Title),
            "player options opens playlist picker for current song");
        Dismiss();
        var album = songs.GroupBy(s => s.AlbumKey).MaxBy(g => g.Count())!;
        Navigate("Album", album.Key);
        UpdateLayout();
        void CheckTransport()
        {
            Button Control(string hint) => Descendants<Button>(host).Single(b => b.ToolTip as string == hint);
            bool muted = player.IsMuted;
            if (!muted) Click(Control("Mute"));
            string startPage = page, startDetail = detail;
            foreach (string name in new[] { "Shuffle", "Repeat list", "Playback options", "Up next" })
            {
                var off = Control(name);
                Check(off.Opacity == Control("Mute").Opacity && off.Opacity == .4, page + " " + name + " matches muted speaker");
                var popup = name == "Playback options" ? PlaybackMenu(off) : null;
                if (popup != null) popup.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                else Click(off);
                var on = Control(name);
                Check(on.Opacity == 1 && on.Content is Border { Background: SolidColorBrush brush, OpacityMask: ImageBrush mask }
                    && brush.Color == BrushOf(ActiveInk).Color && mask.ImageSource is BitmapSource source && PeakAlpha(source) == 255,
                    page + " " + name + " active at full contrast");
                if (popup != null) popup.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
                else Click(on);
                Check(Control(name).Opacity == .4, page + " " + name + " dims again");
            }
            if (page != startPage) Navigate(startPage, startDetail);
            if (!muted) Click(Control("Mute"));
            UpdateLayout();
        }
        static byte PeakAlpha(BitmapSource source)
        {
            var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, source.PixelWidth * 4, 0);
            return pixels.Where((_, i) => i % 4 == 3).Max();
        }
        CheckTransport();
        var list = Descendants<SongList>(host).Single();
        var scroller = Descendants<ScrollViewer>(list).First();
        CheckWheel(scroller, "Song list");
        scroller.ScrollToVerticalOffset(440);
        UpdateLayout();
        var offset = scroller.VerticalOffset;
        var rows = Descendants<TrackLine>(list).ToArray();
        double[] Locations() => rows.Select(r => r.TranslatePoint(new Point(), host).Y).ToArray();
        var positions = Locations();
        var original = song;
        song = AlbumSongs(album.Key)[Math.Min(album.Count() - 1, 9)];
        RefreshPlayer();
        UpdateLayout();
        Check(list == Descendants<SongList>(host).Single() && scroller.VerticalOffset == offset &&
            rows.Length > 0 && positions.SequenceEqual(Locations()), $"track rows fixed at scroll offset {offset}");
        var thumb = Descendants<Thumb>(scroller).FirstOrDefault(x => x.IsVisible);
        if (thumb != null)
        {
            var mark = Descendants<Border>(thumb).First(b => b.Name == "rail");
            Check(mark.Width <= 6 && thumb.ActualWidth > mark.Width, "slim thumb with larger pointer area");
        }
        song = original;
        Navigate("Now");
        UpdateLayout();
        CheckTransport();
        var play = Descendants<Button>(host).First(b => b.ToolTip as string == "Play or pause");
        Check(play.ActualHeight == play.ActualWidth && play.FocusVisualStyle == FindResource("RoundFocus"),
            "circular keyboard focus for Play");
        Check(play.InputHitTest(new Point(1, 1)) == null &&
            play.InputHitTest(new Point(play.ActualWidth / 2, play.ActualHeight / 2)) != null,
            "play circle excludes square corners");
        if (songs.Count >= 4)
        {
            var before = songs.Take(3).ToArray();
            var savedQueue = queue;
            queue = [];
            Navigate("Queue");
            UpdateLayout();
            var empty = Descendants<TextBlock>(host).Single(t => t.Text == "Queue is empty");
            var body = (Grid)empty.Parent;
            var center = empty.TranslatePoint(new Point(empty.ActualWidth / 2, empty.ActualHeight / 2), body);
            Check(Math.Abs(center.X - body.ActualWidth / 2) < 1 &&
                Math.Abs(center.Y - (body.ActualHeight + body.RowDefinitions[0].ActualHeight) / 2) < 1,
                "empty queue label centered in list area");
            queue = before.ToList();
            Render();
            UpdateLayout();
            SongList VisibleList() => Descendants<SongList>(host).Single();
            var queueCard = (Border)((Grid)VisibleList().Parent).Parent;
            var heading = Descendants<TextBlock>(queueCard).Single(t => t.Text == "Up next");
            var firstRow = (ListBoxItem)VisibleList().ItemContainerGenerator.ContainerFromIndex(0);
            var artwork = Descendants<Border>(firstRow).First(b => b.Width == QueueArtSize && b.Height == QueueArtSize);
            double above = heading.TranslatePoint(new Point(), queueCard).Y;
            double below = artwork.TranslatePoint(new Point(), queueCard).Y - above - heading.ActualHeight;
            Check(Math.Abs(above - below) <= 2, $"balanced Up next spacing ({above:F1} above, {below:F1} below)");
            Check(queueCard.Opacity == 1 && queueCard.Background is LinearGradientBrush fill &&
                fill.Opacity == QueueCardOpacity && heading.Opacity == 1 && artwork.Opacity == 1,
                "queue transparency applies to the background alone");
            static Point Handle(SongList view, int index)
            {
                var container = (ListBoxItem)view.ItemContainerGenerator.ContainerFromIndex(index);
                var grip = Descendants<Border>(container).Single(b => b.Name == "ReorderGrip");
                return grip.TranslatePoint(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2), view);
            }
            static int HighlightedIndex(SongList view)
            {
                var mark = Descendants<Border>(view).SingleOrDefault(b => b.Name == "DragSourceHighlight");
                return mark == null ? -1 : view.ItemContainerGenerator.IndexFromContainer(ItemsControl.ContainerFromElement(view, mark));
            }
            void DragHandle(int from, int to)
            {
                var view = VisibleList();
                var end = Handle(view, to);
                var grip = Descendants<Border>(view).First(b => b.Name == "ReorderGrip");
                Check(grip.Cursor == Cursors.Hand && !view.ForceCursor, "native Windows hand over grip");
                Check(view.Arm(Handle(view, from), out var onButton) && !onButton, "grip captures row " + from);
                Check(view.ForceCursor && view.Cursor == HandCursors.Grabbing && HighlightedIndex(view) == from,
                    "closed hand and immediate source highlight");
                view.Indicate(end);
                Check(HighlightedIndex(view) == from, "highlight stays on grabbed song");
                view.DropAt(end);
                Check(!view.ForceCursor && HighlightedIndex(view) == -1, "drop clears grab feedback");
                UpdateLayout();
            }
            DragHandle(0, 2);
            Check(queue.SequenceEqual(new[] { before[1], before[2], before[0] }) && song == original, "queue down, playing song unchanged");
            DragHandle(2, 0);
            Check(queue.SequenceEqual(before), "queue up");
            var q = VisibleList();
            q.Arm(Handle(q, 0), out _);
            q.Indicate(Handle(q, 1));
            q.CancelDrag();
            Check(!q.ForceCursor && HighlightedIndex(q) == -1, "cancel clears grab feedback");
            q.DropAt(Handle(q, 1));
            Check(queue.SequenceEqual(before), "cancel leaves order unchanged");
            if (songs.Count >= 80)
            {
                queue = songs.Take(80).ToList();
                Render();
                UpdateLayout();
                q = VisibleList();
                var scroll = Descendants<ScrollViewer>(q).First();
                q.Arm(Handle(q, 0), out _);
                scroll.ScrollToVerticalOffset(88 * 49);
                UpdateLayout();
                Check(HighlightedIndex(q) == -1, "recycled rows do not inherit source highlight");
                scroll.ScrollToTop();
                UpdateLayout();
                Check(HighlightedIndex(q) == 0, "source highlight returns after scrolling");
                q.CancelDrag();
                scroll.ScrollToVerticalOffset(88 * 49);
                UpdateLayout();
                var moved = queue[50];
                DragHandle(50, 52);
                Check(queue[52] == moved && Descendants<ScrollViewer>(VisibleList()).First().VerticalOffset > 4000,
                    "reorder beyond 45 items preserves scroll position");
            }
            queue = savedQueue;
            var test = new Mix { Name = Guid.NewGuid().ToString(), Keys = before.Select(x => x.Id).ToList() };
            mixes.Add(test);
            try
            {
                Navigate("Playlists", test.Name);
                Check(test.Recent == 0, "browsing a playlist leaves Recents unchanged");
                UpdateLayout();
                var controls = (StackPanel)Descendants<Button>(host).Single(b => b.ToolTip as string == "Playlist options").Parent;
                var labels = controls.Children.OfType<Button>().Take(3).Select(System.Windows.Automation.AutomationProperties.GetName);
                Check(labels.SequenceEqual(["Play all", "Shuffle", "Add songs"]) &&
                    controls.ActualWidth >= controls.DesiredSize.Width - 1, "playlist Shuffle beside Play all");
                DragHandle(2, 0);
                Check(Mix.Read(db).Single(m => m.Name == test.Name).Keys.SequenceEqual(new[] { before[2].Id, before[0].Id, before[1].Id }),
                    "playlist order persisted");
                test.Name += " renamed";
                test.Recent = DateTime.UtcNow.Ticks;
                homeLayout = HomeLayout.Default;
                Navigate("Home");
                UpdateLayout();
                string tile = test.Name + " · Playlist";
                Click(Descendants<Button>(host).Single(b => b.ToolTip as string == tile));
                Check(page == "Playlists" && detail == test.Name && CurrentMix == test, "recent tile opens renamed playlist");
                test.Deleted = true;
                Navigate("Home");
                UpdateLayout();
                Check(!Descendants<Button>(host).Any(b => b.ToolTip as string == tile), "deleted playlist leaves Recents");
            }
            finally
            {
                homeLayout = savedLayout;
                mixes.Remove(test);
                db.Put("mixes", mixes);
            }
        }
        Navigate("Tracks");
        UpdateLayout();
        var trackThumb = Descendants<Thumb>(host).FirstOrDefault(t => t.IsVisible);
        if (trackThumb != null)
            Check(trackThumb.ActualHeight >= 32, "minimum thumb length on long lists");
    }
}
