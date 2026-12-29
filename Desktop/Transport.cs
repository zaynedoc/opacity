using Avalonia.Automation;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    readonly List<Action> transportRefresh = [];
    readonly List<Action> largeRefresh = [];
    bool settingMeters;
    int revision = -1;
    Song? showing;
    string? failure;

    void Run(Action operation)
    {
        int count = player.Completions;
        try
        {
            operation();
            if (playingMix != null && ((pendingMix && player.Position > 0) || count != player.Completions))
            {
                pendingMix = false;
                playingMix.Recent = DateTime.UtcNow.Ticks;
                var stored = Mix.Read(db);
                var active = stored.FirstOrDefault(m => !m.Deleted && m.Name == playingMix.Name);
                if (active != null) active.Recent = playingMix.Recent;
                db.Put("mixes", stored);
                if (page.Name == "Home" && count == player.Completions) ShowPage();
            }
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            Notify(ex.Message);
            Console.Error.WriteLine(ex);
        }
        if (count != player.Completions) listening = null;
        if (count != player.Completions && page.Name is "History" or "Home" or "Top") ShowPage();
        Refresh();
    }

    void Refresh()
    {
        bool changed = player.Revision != revision;
        revision = player.Revision;
        var current = player.Current;
        if (showing != current)
        {
            showing = current;
            Mini.IsVisible = selection == null;
            MiniCover.Content = Cover(current?.Cover, 52);
            AutomationProperties.SetName(Current, current == null ? "Set up library" : $"Now playing · {current.Title} · {current.Artist}");
            MiniTitle.Text = current?.Title;
            MiniArtist.Text = current?.Artist;
            if (selection == null && activeRows?.ItemsSource is Slot[] rows && current != null)
                activeRows.SelectedIndex = Array.FindIndex(rows, s => s.Track == current);
        }
        if (Full.IsVisible && changed) FullPlayer();
        settingMeters = true;
        try
        {
            foreach (var update in transportRefresh) update();
            if (Full.IsVisible) foreach (var update in largeRefresh) update();
        }
        finally { settingMeters = false; }
        if (player.Playing && !clock.IsEnabled) clock.Start();
        if (!player.Playing) clock.Stop();
    }

    void Watch(bool large, Action update) => (large ? largeRefresh : transportRefresh).Add(update);

    Control Transport(bool large)
    {
        var shuffle = ButtonOf(Icon(1, large ? 22 : 17), () => Run(player.Shuffle), "icon", "Shuffle");
        var prev = ButtonOf(Icon(2, large ? 37 : 29), () => Run(player.Previous), "icon", "Previous");
        var next = ButtonOf(Icon(4, large ? 37 : 29), () => Run(player.Next), "icon", "Next");
        var repeat = ButtonOf(Icon(5, large ? 20 : 15), () => Run(() => player.Repeat = !player.Repeat), "icon", "Repeat list");
        var toggle = ButtonOf(null!, () => { if (player.Current == null) Go("Settings"); else Run(player.Toggle); }, "icon", "Play or pause");
        int size = large ? 60 : 36;
        toggle.Width = toggle.Height = size;
        var symbol = new PathIcon { Width = large ? 21 : 14, Height = large ? 22 : 15 };
        if (large)
        {
            toggle.CornerRadius = new(30);
            symbol.Classes.Add("invert");
            toggle.Content = new Border { Width = 60, Height = 60, CornerRadius = new(30), Child = symbol }.Style("play");
        }
        else toggle.Content = symbol;
        var play = Geometry.Parse("M0 0 L14 8 L0 16 Z");
        var pause = Geometry.Parse("M0 0H5V16H0Z M9 0H14V16H9Z");
        Watch(large, () =>
        {
            if (symbol.Data != (player.Playing ? pause : play))
                AutomationProperties.SetName(toggle, player.Playing ? "Pause" : "Play");
            symbol.Data = player.Playing ? pause : play;
            shuffle.Opacity = player.Shuffled ? 1 : .45;
            repeat.Opacity = player.Repeat ? 1 : .45;
        });
        var group = Line(large ? 15 : 5, shuffle, prev, toggle, next, repeat);
        group.HorizontalAlignment = HorizontalAlignment.Center;
        return group;
    }

    Control Meter(bool large, bool mini = false, bool volume = false)
    {
        var layer = GridOf();
        layer.Height = mini ? 3 : 20;
        if (volume) layer.Width = 73;
        var rail = layer.Put(new Border { Height = 3, CornerRadius = new(2) }.Style("rule"));
        var fill = layer.Put(new Border { Height = 3, CornerRadius = new(2), HorizontalAlignment = HorizontalAlignment.Left }.Style("elapsed"));
        var thumb = layer.Put(new Border { Height = 9, Width = 9, CornerRadius = new(5), HorizontalAlignment = HorizontalAlignment.Left }.Style("elapsed"));
        thumb.IsVisible = large && !volume;
        var slider = layer.Put(new Slider
        {
            Maximum = 1, Minimum = 0, SmallChange = .03, LargeChange = .1,
            Opacity = .001, MinHeight = 0, Height = layer.Height
        });
        AutomationProperties.SetName(slider, volume ? "Volume" : "Playback position");
        void UpdatePointer(PointerEventArgs e)
        {
            var width = slider.Bounds.Width;
            if (width > 0) slider.Value = Math.Clamp(e.GetPosition(slider).X / width, 0, 1);
            e.Handled = true;
        }
        slider.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(slider).Properties.IsLeftButtonPressed) return;
            slider.Focus();
            e.Pointer.Capture(slider);
            UpdatePointer(e);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        slider.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (e.Pointer.Captured == slider) UpdatePointer(e);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        slider.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.Pointer.Captured != slider) return;
            e.Pointer.Capture(null);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        slider.ValueChanged += (_, _) =>
        {
            if (settingMeters) return;
            if (volume) Run(() => player.SetVolume((int)Math.Round(slider.Value * 100)));
            else Run(() => player.Seek(slider.Value * player.Duration));
        };
        void Draw()
        {
            double ratio = volume ? (player.Muted ? 0 : player.Volume / 100d)
                : Math.Clamp(player.Position / Math.Max(.001, player.Duration), 0, 1);
            slider.IsEnabled = volume || player.Active;
            slider.Value = ratio;
            fill.Width = rail.Bounds.Width * ratio;
            thumb.Margin = new(Math.Max(0, rail.Bounds.Width - 9) * ratio, 0, 0, 0);
        }
        layer.SizeChanged += (_, _) =>
        {
            var was = settingMeters;
            settingMeters = true;
            try { Draw(); } finally { settingMeters = was; }
        };
        Watch(large, Draw);
        return layer;
    }

    static void Menu(Button anchor, params (string Label, Action Run)[] items)
    {
        var menu = new ContextMenu();
        foreach (var (label, action) in items)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        menu.Open(anchor);
    }

    Control Options(bool large)
    {
        Button options = null!;
        options = ButtonOf(Icon(22, 19), () => Menu(options,
            ("Save queue as playlist…", () => SaveList(WithCurrent())),
            ("Add music folder…", async () => await ChooseFolder()),
            ("Return home", () => Go("Home")),
            ("Clear upcoming tracks", () => Run(player.Clear)),
            ("Reset volume to 35%", () => Run(() => player.SetVolume(35))),
            ("Stop playback", () => Run(player.Stop))), "icon", "Playback options");
        var mute = ButtonOf(Icon(23, 23), () => Run(player.Mute), "icon", "Mute");
        var queue = ButtonOf(Icon(24, 19), () => Go(page.Name == "Queue" ? "Now" : "Queue"), "icon", "Up next");
        Watch(large, () =>
        {
            mute.Opacity = player.Muted || player.Volume == 0 ? .4 : 1;
            queue.Opacity = page.Name == "Queue" ? 1 : .5;
        });
        options.Opacity = .55;
        var controls = Line(1, options, mute, Meter(large, volume: true), queue);
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        return controls;
    }

    Song[] WithCurrent() => player.Current is Song s ? [s, .. player.Upcoming] : [];

    void FullPlayer()
    {
        largeRefresh.Clear();
        FullGrid.Children.Clear();
        bool queue = page.Name == "Queue";
        var song = player.Current;
        var group = FullGrid.Put(GridOf(queue ? "2*,3*" : "52*,48*"));
        group.ColumnSpacing = queue ? 42 : 56;
        var art = new Viewbox { Child = Cover(song?.Cover, 458), MaxWidth = 495, MaxHeight = 495 };
        var title = Label(song?.Title ?? "Nothing playing", queue ? 27 : 36, true);
        title.TextAlignment = TextAlignment.Center;
        var info = Label(song == null ? "" : $"{song.Artist}   ·   {song.Album}", queue ? 15 : 19, false, "sub");
        info.TextAlignment = TextAlignment.Center;
        var times = GridOf("*,auto");
        var elapsed = times.Put(Label("", 13, false, "sub"));
        var duration = times.Put(Label("", 13, false, "sub"), 1);
        Watch(true, () => { elapsed.Text = Time(player.Position); duration.Text = Time(player.Duration); });
        var controls = Stack(queue ? 7 : 14, title, info, Stack(0, Meter(true), times), Transport(true), Options(true));
        controls.VerticalAlignment = VerticalAlignment.Center;
        if (!queue)
        {
            art.Margin = new(24, 46);
            controls.Margin = new(0, 0, 24, 0);
            group.Put(art);
            group.Put(controls, 1);
            return;
        }
        var left = group.Put(GridOf("*", "*,Auto"));
        left.Margin = new(0, 22, 0, 18);
        art.Margin = new(0, 0, 0, 14);
        left.Put(art);
        left.Put(controls, 0, 1);
        var panel = GridOf("*", "Auto,*");
        group.Put(Panel(panel, 24), 1);
        var header = panel.Put(GridOf("*,Auto"));
        header.Put(Label("Up next", 23, true));
        header.Put(ButtonOf("Clear queue", () => Run(player.Clear)), 1);
        if (player.Upcoming.Count == 0)
            panel.Put(Label("Your queue is empty.", 15, false, "sub"), 0, 1).HorizontalAlignment = HorizontalAlignment.Center;
        else
        {
            int version = player.Revision;
            var list = Rows(player.Upcoming.Select((song, index) => new Slot(song, index)).ToArray(), slot =>
            {
                var row = GridOf("22,58,*,54,36");
                row.Tag = new Site("", Take: () => new([slot.Track], []), Index: slot.Index, QueueVersion: version);
                row.Background = Brushes.Transparent;
                row.Put(Label("⠿", 15, false, "sub"));
                row.Put(Cover(slot.Track.Cover, 45), 1);
                row.Put(Stack(2, Label(slot.Track.Title), Label(slot.Track.Artist, 13, false, "sub")), 2).VerticalAlignment = VerticalAlignment.Center;
                row.Put(Label(Time(slot.Track.Seconds), 13, false, "sub"), 3);
                int i = slot.Index;
                Button dots = null!;
                void QueueAction(Action change)
                {
                    if (player.Revision == version) Run(change);
                    else Notify("The queue changed. Select the track again.");
                }
                dots = ButtonOf(Icon(37, 17), () => Menu(dots,
                    ("Play now", () => QueueAction(() => player.Jump(i))),
                    ("Add to playlist…", () => ChooseTargets(new([slot.Track], []))),
                    ("Move up", () => QueueAction(() => player.Move(i, -1))),
                    ("Move down", () => QueueAction(() => player.Move(i, 1))),
                    ("Remove", () => QueueAction(() => player.Move(i, 0)))), "icon", "Queue options");
                dots.Opacity = .55;
                row.Put(dots, 4);
                return row;
            }, index => Run(() => player.Jump(index)));
            list.Classes.Add("queue");
            list.Margin = new(0, 11, 0, 0);
            panel.Put(list, 0, 1);
        }
    }

    sealed record Slot(Song Track, int Index);
}
