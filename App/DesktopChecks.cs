using System.Windows.Controls.Primitives;
using System.Windows.Shell;
namespace Opal;

internal partial class Shell
{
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
        var library = Descendants<Button>(header).Single(b => b.ToolTip as string == "Library");
        Click(library);
        Check(page == "Albums" && Hit(backButton) && !forwardButton.IsEnabled, "Library and clickable Back");
        Check(Math.Abs(library.Padding.Left - library.Padding.Right) < .01, "Library has equal padding");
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
        Navigate("Settings");
        Click(backButton);
        Check(page == "Search" && search.Text == "Eve" && forwardButton.IsEnabled, "search restored");
        var home = Descendants<Button>(header).Single(b => b.ToolTip as string == "Home");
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
            var left = (FrameworkElement)header.Children[0];
            var box = (Border)header.Children[1];
            var right = (FrameworkElement)header.Children[2];
            var edge = box.TranslatePoint(new Point(box.ActualWidth, 0), header).X;
            Check(left.TranslatePoint(new Point(left.ActualWidth, 0), header).X < box.TranslatePoint(new Point(), header).X
                && edge < right.TranslatePoint(new Point(), header).X && search.ActualWidth > 80
                && Hit(backButton) && Hit(home) && Hit(library), $"minimum-width header at {percent}%");
        }
        Width = initialWidth;
        SetScale(initial, save: false);
        UpdateLayout();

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

        var menu = PlaybackMenu(Descendants<Button>(host).Single(b => b.ToolTip as string == "Playback options"));
        menu.Measure(new Size(500, 500));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        Check(Descendants<MenuItem>(menu).Count() == 4 && Descendants<TextBlock>(menu).Any(),
            "popup items use the custom template");
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth), (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(menu);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(Program.Root, "Menu.png")))
            png.Save(stream);

        if (songs.Count == 0)
            return;
        var album = songs.GroupBy(s => s.AlbumKey).MaxBy(g => g.Count())!;
        Navigate("Album", album.Key);
        UpdateLayout();
        void CheckTransport()
        {
            Button Control(string hint) => Descendants<Button>(host).Single(b => b.ToolTip as string == hint);
            bool muted = player.IsMuted;
            if (!muted) Click(Control("Mute"));
            string startPage = page, startDetail = detail;
            foreach (string name in new[] { "Shuffle", "Repeat one", "Playback options", "Up next" })
            {
                var off = Control(name);
                Check(off.Opacity == Control("Mute").Opacity && off.Opacity == .4, page + " " + name + " matches muted speaker");
                var popup = name == "Playback options" ? PlaybackMenu(off) : null;
                if (popup != null) popup.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                else Click(off);
                var on = Control(name);
                Check(on.Opacity == 1 && on.Content is Border { Background: SolidColorBrush brush, OpacityMask: ImageBrush mask }
                    && brush.Color == Colors.White && mask.ImageSource is BitmapSource source && PeakAlpha(source) == 255,
                    page + " " + name + " active white at full opacity");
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
            queue = before.ToList();
            Navigate("Queue");
            UpdateLayout();
            SongList VisibleList() => Descendants<SongList>(host).Single();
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
                DragHandle(2, 0);
                Check(Mix.Read(db).Single(m => m.Name == test.Name).Keys.SequenceEqual(new[] { before[2].Id, before[0].Id, before[1].Id }),
                    "playlist order persisted");
                test.Name += " renamed";
                test.Recent = DateTime.UtcNow.Ticks;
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
