using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace Opacity.Desktop;

internal sealed partial class MainWindow : Window
{
    readonly Library db = new(Program.Root, portable: true);
    readonly Player player;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(115) };
    readonly DispatcherTimer noticeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly Dictionary<string, Button> nav = [];
    readonly Stack<Page> back = new(), forward = new();
    readonly Button previousPage, nextPage;
    readonly record struct Page(string Name, string Key = "");
    Page page = new("Home");
    Song[] songs = [];
    Dictionary<string, Song> byId = [];
    List<Mix> mixes = [];
    Mix? playingMix;
    bool pendingMix;
    string theme = "Dark", tab = "Albums", sort = "Title", albumSort = "Recently added";
    bool busy, closed, suppressSearch;
    int generation, offset, columns;
    ListBox? activeRows;

    public MainWindow()
    {
        InitializeComponent();
        player = new(db);
        SetZoom(db.Get("uiScale", 75), false);
        SetTheme(db.Get("previewTheme", db.Get("theme", "Dark")));
        wheelSpeed = Math.Clamp(db.Get("scrollSpeed", 120), 50, 200);
        AddHandler(PointerWheelChangedEvent, ScrollWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        void NavItem(string name, string label, string icon)
        {
            nav[name] = ButtonOf(Glyph(icon), () => Go(name == "Library" ? tab : name), "icon", label);
            Nav.Children.Add(nav[name]);
        }
        NavItem("Home", "Home", "M2,11.5 L12,2.4 Q13,1.6 14,2.4 L24,11.5 M5,8.8 V21 Q5,23 7,23 H10 V15 H16 V23 H19 Q21,23 21,21 V8.8");
        NavItem("Library", "Library", "M4,3 H10 L13,6 H22 Q24,6 24,8 V21 Q24,23 22,23 H4 Q2,23 2,21 V5 Q2,3 4,3 Z M8,17 H18");
        NavItem("History", "Listening stats", "M3,22 V15 H7 V22 Z M11,22 V4 H15 V22 Z M19,22 V10 H23 V22 Z");
        NavItem("Settings", "Settings", "M10.8,2.2 H15.2 L15.9,4.8 18,6 20.8,5.4 23,9.2 21,11.3 V14.7 L23,16.8 20.8,20.6 18,20 15.9,21.2 15.2,23.8 H10.8 L10.1,21.2 8,20 5.2,20.6 3,16.8 5,14.7 V11.3 L3,9.2 5.2,5.4 8,6 10.1,4.8 Z M9.4,13 A3.6,3.6 0 1 1 16.6,13 A3.6,3.6 0 1 1 9.4,13 Z");
        previousPage = ButtonOf(Glyph("M2,12 H24 M11,3 L2,12 L11,21"), () => Travel(back, forward), "icon", "Back");
        nextPage = ButtonOf(Glyph("M2,12 H24 M15,3 L24,12 L15,21"), () => Travel(forward, back), "icon", "Forward");
        Trail.Children.Add(previousPage);
        Trail.Children.Add(nextPage);
        ConnectDrag();
        SearchHistory.Click += (_, _) => RecentSearches();
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { RememberQuery(); activeRows?.Focus(); e.Handled = true; }
            if (e.Key == Key.Down && string.IsNullOrWhiteSpace(SearchBox.Text)) { RecentSearches(); e.Handled = true; }
        };
        SearchBox.TextChanged += (_, _) =>
        {
            if (suppressSearch || (SearchBox.Text ?? "") == (page.Name == "Search" ? page.Key : "")) return;
            if (string.IsNullOrEmpty(SearchBox.Text) && page.Name == "Search") Travel(back, forward);
            else Go("Search", SearchBox.Text ?? "");
        };
        AddFolder.Click += async (_, _) => await ChooseFolder();
        Current.Click += (_, _) => Go(player.Current == null ? "Settings" : "Now");
        SmallTransport.Content = Transport(false);
        SmallOptions.Content = Options(false);
        MiniBar.Content = Meter(false, true);
        clock.Tick += (_, _) => Run(player.Tick);
        noticeTimer.Tick += (_, _) => { Notice.IsVisible = false; noticeTimer.Stop(); };
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerPressed += (_, e) =>
        {
            if (Overlay.IsVisible) return;
            var buttons = e.GetCurrentPoint(this).Properties;
            if (buttons.IsXButton1Pressed) Travel(back, forward);
            if (buttons.IsXButton2Pressed) Travel(forward, back);
        };
        Closing += (_, e) =>
        {
            if (busy) { e.Cancel = true; Notify("Wait for the library update to finish."); }
        };
        Closed += (_, _) =>
        {
            closed = true;
            EndDrag();
            visit?.Cancel();
            clock.Stop();
            noticeTimer.Stop();
            player.Dispose();
            try { db.Put("volume", player.Volume / 100d); } catch (Exception ex) { Console.Error.WriteLine(ex); }
        };
        SizeChanged += (_, _) =>
        {
            var count = Math.Clamp((int)((BodyWidth - 62) / 153), 4, 9);
            if (columns != count && !busy)
            {
                columns = count;
                if (songs.Length > 0 && page.Name is "Home" or "Albums" or "Artists" or "Playlists" or "Genres" or "Search" or "Matches" or "History") ShowPage();
            }
        };
        if (Program.Capture != null || (Program.Sample != null && Program.Minutes == 0))
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            Opacity = 0;
        }
        PageArea.Children.Add(Label("Opening library…"));
        Opened += async (_, _) =>
        {
            await Reload();
            if (Program.Capture != null) await CheckWindow(Program.Capture);
            else if (Program.Sample != null) await SamplePlayback(Program.Sample);
        };
    }

    void Notify(string text)
    {
        Message.Text = text;
        Notice.IsVisible = true;
        noticeTimer.Stop();
        noticeTimer.Start();
    }

    void SetTheme(string value)
    {
        theme = value;
        Application.Current!.RequestedThemeVariant = theme switch
        {
            "Dark" => ThemeVariant.Dark, "Light" => ThemeVariant.Light, _ => ThemeVariant.Default
        };
    }

    async Task Reload(string? folder = null)
    {
        if (busy || closed) return;
        EndDrag();
        busy = true;
        AddFolder.IsEnabled = false;
        string? report = null;
        try
        {
            if (folder != null)
            {
                Notify("Reading music folder…");
                report = await Task.Run(() => db.Import("", false, Path.GetFullPath(folder), text =>
                    Dispatcher.UIThread.Post(() => Notify(text))));
                var saved = db.Get("previewFolders", Array.Empty<string>());
                db.Put("previewFolders", saved.Append(folder).Distinct(TrackPath.Comparer).ToArray());
            }
            var snapshot = await Task.Run(() => (Songs: db.Load().ToArray(), Mixes: Mix.Read(db), Links: db.Links()));
            var missing = await Availability.Missing(snapshot.Songs, default);
            var songsBeforeLoad = songs;
            listening = null;
            songs = snapshot.Songs;
            mixes = snapshot.Mixes.Where(m => !m.Deleted).ToList();
            if (playingMix != null) playingMix = mixes.FirstOrDefault(m => m.Name == playingMix.Name);
            byId = songs.ToDictionary(s => s.Id);
            var aliases = snapshot.Links.Where(m => m.Accepted).ToDictionary(m => m.Old, m => m.New);
            foreach (var id in aliases.Keys)
                if (byId.TryGetValue(Library.Canonical(id, aliases), out var song)) byId[id] = song;
            foreach (var s in songs) s.Missing = missing.Contains(s.Path);
            // An end event can arrive after the background read but before this handoff.
            foreach (var old in songsBeforeLoad)
                if (byId.TryGetValue(old.Id, out var current) && current.Local < old.Local)
                {
                    current.Local = old.Local;
                    current.Recent = Math.Max(current.Recent, old.Recent);
                }
            player.Rebind(byId);
            if (player.Current == null)
                player.Select(songs.Where(s => !s.Missing).OrderByDescending(s => s.Recent).ThenBy(s => s.Title).FirstOrDefault());
            if (report != null) Notify(report);
        }
        catch (Exception ex)
        {
            Notify(ex.Message);
            if (Program.Capture != null || Program.Sample != null) Program.Result = 1;
        }
        finally
        {
            busy = false;
            AddFolder.IsEnabled = true;
            Refresh();
            ShowPage();
        }
    }

    async Task ChooseFolder()
    {
        if (busy) return;
        try
        {
            if (!StorageProvider.CanPickFolder)
            {
                Go("Settings");
                Notify("Enter the music folder path in Settings.");
                return;
            }
            var folder = (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Add music folder" })).FirstOrDefault();
            if (folder?.TryGetLocalPath() is string path) await Reload(path);
        }
        catch (Exception) { Go("Settings"); Notify("Enter the music folder path in Settings."); }
    }

    void Travel(Stack<Page> from, Stack<Page> to)
    {
        if (!from.TryPop(out var target)) return;
        to.Push(page);
        page = target;
        ShowPage();
    }

    void Go(string name, string key = "")
    {
        if (name != "Search") RememberQuery();
        var target = new Page(name, key);
        if (target != page)
        {
            if (name != "Search" || page.Name != "Search") back.Push(page);
            forward.Clear();
            page = target;
        }
        ShowPage();
    }

    void ShowPage()
    {
        visit?.Cancel();
        visit = null;
        ClearSelection();
        activeMix = null;
        trackChoices = null;
        generation++;
        columns = Math.Clamp((int)((BodyWidth - 62) / 153), 4, 9);
        activeRows = null;
        previousPage.IsEnabled = back.Count != 0;
        nextPage.IsEnabled = forward.Count != 0;
        suppressSearch = true;
        string text = page.Name == "Search" ? page.Key : "";
        if (SearchBox.Text != text) SearchBox.Text = text;
        suppressSearch = false;
        foreach (var (name, button) in nav)
            button.Opacity = name == page.Name || name == "Library" && (Tabs.Contains(page.Name) || page.Name is "Album" or "Playlist" or "Artist" or "Genre") ? 1 : .43;
        bool full = page.Name is "Queue" or "Now";
        Full.IsVisible = full;
        Browse.IsVisible = !full;
        PageArea.Children.Clear();
        FullGrid.Children.Clear();
        largeRefresh.Clear();
        if (full) { FullPlayer(); Refresh(); return; }
        if (player.Current == null)
        {
            MiniCover.Content = Cover(null, 52);
            Avalonia.Automation.AutomationProperties.SetName(Current, "Set up library");
            MiniTitle.Text = "Open your music library";
            MiniArtist.Text = songs.Length == 0 ? "Choose a music folder" : "Reconnect your music folder";
            Mini.IsVisible = true;
        }
        PageArea.Put(page.Name switch
        {
            "Settings" => SettingsPage(),
            "History" => HistoryPage(),
            "Search" or "Matches" => SearchPage(),
            "Top" => TopPage(),
            _ when songs.Length == 0 => EmptyPage(),
            "Home" => HomePage(),
            _ => LibraryPage()
        });
    }

    void Keys(object? sender, KeyEventArgs e)
    {
        if (Overlay.IsVisible)
        {
            if (e.Key == Key.Escape) { Dismiss(); e.Handled = true; }
            return;
        }
        if (SelectionKey(e)) { e.Handled = true; return; }
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && e.Key is Key.Add or Key.OemPlus) SetZoom(zoom + 5);
        else if (ctrl && e.Key is Key.Subtract or Key.OemMinus) SetZoom(zoom - 5);
        else if (ctrl && e.Key is Key.D0 or Key.NumPad0) SetZoom(75);
        else if (e.Key == Key.BrowserBack) Travel(back, forward);
        else if (e.Key == Key.BrowserForward) Travel(forward, back);
        else if (e.Key == Key.F && ctrl) { SearchBox.Focus(); SearchBox.SelectAll(); }
        else if (e.Key == Key.Escape) { Travel(back, forward); PageArea.Focus(); }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Alt) && e.Key is Key.Left or Key.Right)
        {
            if (e.Key == Key.Left) Travel(back, forward); else Travel(forward, back);
        }
        else if (e.Source is TextBox || SearchBox.IsKeyboardFocusWithin) return;
        else if (e.Key == Key.Space && e.Source is not Button) Run(player.Toggle);
        else return;
        e.Handled = true;
    }
}
