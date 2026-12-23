namespace Opal;

internal partial class Shell
{
    readonly Dictionary<string, ImageBrush> images = new();
    Border AlbumArt(Song track, double size, double radius)
    {
        var fallback = Art(track.Cover, size, radius);
        if (size < 215 || track.Missing)
            return fallback;
        var key = "embedded:" + track.AlbumKey;
        try
        {
            if (!images.TryGetValue(key, out var brush))
            {
                using var file = TagLib.File.Create(track.Path);
                var raw = file.Tag.Pictures.FirstOrDefault()?.Data.Data;
                if (raw == null || raw.Length == 0 || raw.Length > 24 * 1024 * 1024)
                    return fallback;
                using var stream = new MemoryStream(raw);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = stream;
                bmp.DecodePixelWidth = 1000;
                bmp.EndInit();
                bmp.Freeze();
                brush = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                brush.Freeze();
                images[key] = brush;
            }
            fallback.Child = null;
            fallback.Background = brush;
        }
        catch (Exception) { /* Unreadable optional artwork keeps the folder cover. */ }
        return fallback;
    }
    Border Art(string file, double size, double radius = 6)
    {
        var box = Box(I(16), Line, radius, size, size);
        if (string.IsNullOrEmpty(file))
            return box;
        try
        {
            var key = file + (size > 260 ? "large" : "small");
            if (!images.TryGetValue(key, out var brush))
            {
                using var fs = File.OpenRead(file);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = size > 260 ? 900 : 280;
                bmp.StreamSource = fs;
                bmp.EndInit();
                bmp.Freeze();
                brush = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                brush.Freeze();
                if (images.Count > 250)
                    images.Clear();
                images[key] = brush;
            }
            box.Child = null;
            box.Background = brush;
        }
        catch { }
        return box;
    }
    static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
    static FrameworkElement Scroll(UIElement content) => new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
    static T Center<T>(T el) where T : FrameworkElement
    {
        el.HorizontalAlignment = HorizontalAlignment.Center;
        return el;
    }
    static T LeftAligned<T>(T el) where T : FrameworkElement
    {
        el.HorizontalAlignment = HorizontalAlignment.Left;
        return el;
    }
    ContextMenu BuildMenu(Button? anchor, params (string label, Action command)[] actions)
    {
        var m = new ContextMenu
        {
            Style = (Style)Application.Current.FindResource(typeof(ContextMenu)),
            ItemContainerStyle = (Style)Application.Current.FindResource(typeof(MenuItem)),
            PlacementTarget = anchor,
            Placement = anchor == null ? System.Windows.Controls.Primitives.PlacementMode.MousePoint
                                       : System.Windows.Controls.Primitives.PlacementMode.Bottom,
            VerticalOffset = anchor == null ? 0 : 5,
            FontFamily = Face,
            FontSize = 18 * scalePercent / 100d
        };
        m.PreviewMouseWheel += ScrollWheel;
        foreach (var (label, action) in actions)
        {
            var mi = new MenuItem { Header = label };
            mi.Click += (_, _) => action();
            m.Items.Add(mi);
        }
        return m;
    }
    void Menu(params (string label, Action command)[] actions) => BuildMenu(Invoker, actions).IsOpen = true;
    const double MutedIconOpacity = .4;
    static readonly Dictionary<BitmapSource, ImageBrush> transportMasks = new();

    // Both Shuffle exports have 78% opacity baked in. Normalize once per icon
    // so only the toggle state controls brightness, preserving antialiased edges.
    static ImageBrush TransportMask(BitmapSource source)
    {
        if (transportMasks.TryGetValue(source, out var mask)) return mask;
        var original = source;
        int width = source.PixelWidth, height = source.PixelHeight;
        var pixels = new byte[width * height * 4];
        new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, width * 4, 0);
        int peak = 0;
        for (int i = 3; i < pixels.Length; i += 4) peak = Math.Max(peak, (int)pixels[i]);
        if (peak is > 0 and < 255)
        {
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = (byte)((pixels[i] * 255 + peak / 2) / peak);
            source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        }
        mask = new ImageBrush(source);
        mask.Freeze();
        return transportMasks[original] = mask;
    }

    static void StyleToggle(Button button, bool active)
    {
        if (button.Content is Image { Source: BitmapSource source } icon)
            button.Content = new Border
            {
                Width = icon.Width, Height = icon.Height,
                OpacityMask = TransportMask(source)
            };
        var glyph = (Border)button.Content;
        glyph.Background = active ? Brushes.White : BrushOf(Ink);
        button.Opacity = active ? 1 : MutedIconOpacity;
    }
    static Button Link(string label, Action action)
    {
        var t = T(label, 17);
        t.TextDecorations = TextDecorations.Underline;
        return Btn(t, action, label, 32);
    }
    Grid Meter(bool volume, bool large = false)
    {
        var bar = new Grid { Height = large ? 20 : 14, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        if (volume)
            bar.Width = 96;
        double h = large || volume ? 4 : 3;
        var fill = Box(null, Ink, 2, 0, h);
        fill.HorizontalAlignment = HorizontalAlignment.Left;
        var dot = Box(null, Ink, 9, 12, 12);
        dot.HorizontalAlignment = HorizontalAlignment.Left;
        Place(bar, Box(null, Line, 2, double.NaN, h));
        Place(bar, fill);
        if (large)
            Place(bar, dot);
        void Update()
        {
            var val = volume ? (player.IsMuted ? 0 : player.Volume) : active == null ? 0 : Position / Math.Max(.001, duration);
            fill.Width = bar.ActualWidth * Math.Clamp(val, 0, 1);
            dot.Margin = new Thickness(Math.Max(0, fill.Width - 6), 0, 0, 0);
        }
        void Move(MouseEventArgs e)
        {
            double v = Math.Clamp(e.GetPosition(bar).X / Math.Max(1, bar.ActualWidth), 0, 1);
            if (volume)
            {
                player.IsMuted = false;
                player.Volume = v;
            }
            else
                Seek(v);
            Update();
        }
        bar.MouseLeftButtonDown += (_, e) => { bar.CaptureMouse(); Move(e); };
        bar.MouseMove += (_, e) => { if (bar.IsMouseCaptured) Move(e); };
        bar.MouseLeftButtonUp += (_, _) => { bar.ReleaseMouseCapture(); if (volume) db.Put("volume", player.Volume); };
        bar.SizeChanged += (_, _) => Update();
        updates.Add(Update);
        return bar;
    }
    StackPanel Transport(bool big)
    {
        var mix = IconButton(big ? 28 : 1, "Shuffle", Shuffle);
        var prev = IconButton(big ? 29 : 2, "Previous", Previous);
        var next = IconButton(big ? 31 : 4, "Next", Next);
        var loop = IconButton(big ? 32 : 5, "Repeat one", () => { repeat = !repeat; ChangeQueue(); });
        StyleToggle(loop, repeat);
        StyleToggle(mix, shuffle);
        var toggle = IconButton(big ? 30 : 3, "Play or pause", Toggle, big ? 80 : 44);
        var pause = toggle.Content;
        var play = Center(T("▶", big ? 35 : 24, 500, big ? Bg : Ink));
        play.FontFamily = new FontFamily("Segoe UI Symbol");
        UIElement off = big ? Box(play, Ink, 40, 80, 80) : play;
        void Update() => toggle.Content = Playing ? pause : off;
        updates.Add(Update);
        Update();
        int d = big ? (BodyWidth < 1050 ? 16 : 29) : 11;
        return Center(H(mix, Gap(d), prev, Gap(d), toggle, Gap(d), next, Gap(d), loop));
    }
    ContextMenu PlaybackMenu(Button anchor)
    {
        var menu = BuildMenu(anchor,
            ("Add music folder…", ChooseMusic),
            ("Return home", () => Navigate("Home")),
            ("Clear upcoming tracks", () => { queue.Clear(); ChangeQueue(); }),
            ("Reset volume to 35%", () => { player.Volume = .35; db.Put("volume", .35); player.IsMuted = false; RefreshPlayer(); }));
        menu.Opened += (_, _) => StyleToggle(anchor, true);
        menu.Closed += (_, _) => StyleToggle(anchor, false);
        return menu;
    }
    StackPanel Volume()
    {
        var options = IconButton(22, "Playback options", () => PlaybackMenu(Invoker!).IsOpen = true);
        StyleToggle(options, false);
        var mute = IconButton(23, "Mute", () => { player.IsMuted = !player.IsMuted; RefreshPlayer(); });
        mute.Opacity = player.IsMuted ? MutedIconOpacity : 1;
        var show = IconButton(24, "Up next", () => Navigate(page == "Queue" ? "Now" : "Queue"));
        StyleToggle(show, page == "Queue" && song != null);
        return H(options, mute, Meter(true), Gap(14), show);
    }
    FrameworkElement Mini()
    {
        var wrapper = Rows("92", "4");
        wrapper.Background = new ImageBrush(Resource("i6")) { Stretch = Stretch.UniformToFill };
        var g = Cols("*", "a", "*");
        var name = Cols("85", "a");
        Place(name, Art(song?.Cover ?? "", 68, 1));
        var meta = V(T(song?.Title ?? "Open your music library", 20, 500), Space(4), T(song?.Artist ?? "Choose a folder or import from WMPL", 17, 400, Muted));
        meta.VerticalAlignment = VerticalAlignment.Center;
        Place(name, meta, 0, 1);
        var left = Btn(name, () => Navigate(song == null ? "Settings" : "Now"), "Now playing");
        left.HorizontalAlignment = HorizontalAlignment.Left;
        left.VerticalAlignment = VerticalAlignment.Center;
        left.Padding = new Thickness(4, 0, 4, 0);
        g.SizeChanged += (_, _) => meta.MaxWidth = Math.Max(40, g.ColumnDefinitions[0].ActualWidth - 104);
        Place(g, left);
        Place(g, Transport(false), 0, 1);
        var vol = Volume();
        vol.HorizontalAlignment = HorizontalAlignment.Right;
        vol.Margin = new Thickness(0, 0, 18, 0);
        Place(g, vol, 0, 2);
        Place(wrapper, g);
        var meter = Meter(false);
        meter.Margin = new Thickness(0, -5, 0, -5);
        Place(wrapper, meter, 1);
        return wrapper;
    }
    FrameworkElement FullPlayer(bool showQueue)
    {
        double w = Math.Max(860, host.ActualWidth), h = Math.Max(460, host.ActualHeight);
        double side = showQueue ? Math.Min(488, Math.Min(w * .38, h - 336)) : Math.Min(652, Math.Min(h - 40, w * .47));
        side = Math.Max(174, side);
        var panel = Cols(showQueue ? Math.Max(side, 365).ToString("0") : "1.09*", "*");
        panel.Margin = showQueue && h > 850 ? new Thickness(0, 6, 0, 38) : new Thickness(0);
        var pos = T("0:00", 17, 400, Muted);
        var end = T(Clock(song!.Seconds), 17, 400, Muted);
        updates.Add(() => { pos.Text = Clock(active == null ? 0 : Position); end.Text = Clock(active == null ? song.Seconds : duration); });
        var times = Cols("a", "*", "a");
        Place(times, pos);
        Place(times, end, 0, 2);
        var album = Center(T(song.Artist + "  ·  " + song.Album, showQueue ? 20 : 26, 400, Muted));
        var title = T(song.Title, showQueue ? 36 : 50, 700);
        title.TextAlignment = TextAlignment.Center;
        var details = V(title, Space(7), Center(Btn(album, () => Navigate("Album", song.AlbumKey))), Space(showQueue ? 14 : 36), Meter(false, true), Space(4), times, Space(showQueue ? 14 : 23), Transport(true), Space(showQueue ? 12 : 40), Center(Volume()));
        var cover = Btn(AlbumArt(song, side, 9), () => Navigate(showQueue ? "Now" : "Album", song.AlbumKey), height: side, width: side);
        details.VerticalAlignment = VerticalAlignment.Center;
        if (!showQueue)
        {
            Place(panel, Center(cover));
            Place(panel, Pad(details, 50, 0, 32, 0), 0, 1);
        }
        else
        {
            var left = V(Center(cover), Space(h > 850 ? 33 : 23), details);
            left.VerticalAlignment = VerticalAlignment.Center;
            Place(panel, Scroll(left));
            var top = Cols("*", "a");
            Place(top, T("Up next", 32, 700));
            Place(top, Link("Clear queue", () => { queue.Clear(); ChangeQueue(); }), 0, 1);
            var body = Rows("58", "*");
            Place(body, top);
            if (queue.Count == 0)
                Place(body, T("The queue is empty.", 18, 400, Muted), 1);
            else
                Place(body, QueueList(w), 1);
            Place(panel, Pad(Card(body, 33), Math.Min(72, w * .045), 0, 0, 0), 0, 1);
        }
        return panel;
    }
    SongList QueueList(double width)
    {
        var items = queue.ToArray();
        SongList list = null!;
        list = new SongList(items.Length, Row);
        list.EnableReorder(Move);
        return list;

        FrameworkElement Row(int index)
        {
            var item = items[index];
            var row = Cols("39", "77", "*", "74", "42");
            row.Height = 88;
            row.Background = Brushes.Transparent;
            Place(row, Grip());
            Place(row, Art(item.Cover, 60), 0, 1);
            var labels = V(T(item.Title, width < 1100 ? 17 : 20, 500), Space(4), T(item.Artist, 17, 400, Muted));
            labels.VerticalAlignment = VerticalAlignment.Center;
            Place(row, Btn(Pad(labels, 0, 0, 14, 0), () => Play(queue.ToList(), index)), 0, 2);
            Place(row, T(Clock(item.Seconds), 17, 400, Muted), 0, 3);
            var dots = IconButton(37, "Queue options", () => Options(index), 42);
            dots.Name = "RowOptions";
            Place(row, dots, 0, 4);
            row.MouseRightButtonUp += (_, _) => Options(index);
            return row;
        }

        void Options(int index)
        {
            var actions = new List<(string, Action)>();
            if (index > 0) actions.Add(("Move up", () => Move(index, index - 1)));
            if (index + 1 < queue.Count) actions.Add(("Move down", () => Move(index, index + 1)));
            if (index > 0) actions.Add(("Play next", () => Move(index, 0)));
            actions.Add(("Remove", () =>
            {
                if (!host.IsAncestorOf(list)) return;
                PreserveOrderScroll(() => { queue.RemoveAt(index); ChangeQueue(); });
            }));
            Menu(actions.ToArray());
        }

        void Move(int from, int to)
        {
            if (!host.IsAncestorOf(list) || from == to || (uint)from >= queue.Count || (uint)to >= queue.Count)
                return;
            PreserveOrderScroll(() =>
            {
                var item = queue[from];
                queue.RemoveAt(from);
                queue.Insert(to, item);
                if ((from == 0 || to == 0) && !repeat) PrepareNext();
                RefreshPlayer();
            });
        }
    }
}
