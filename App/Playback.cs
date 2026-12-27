using Windows.Media.Playback;
using Windows.Media.Core;
using System.Diagnostics;

namespace Opal;

internal sealed class Listen
{
    readonly List<(double start, double end)> parts = new();
    double from, position;
    bool ended;
    public string Token = Guid.NewGuid().ToString();
    public void Seek(double seconds)
    {
        if (position > from)
            parts.Add((from, position));
        position = from = seconds;
    }
    public void Sample(double p)
    {
        if (p < position - .3 || p > position + 2)
            Seek(p);
        else
            position = Math.Max(position, p);
    }
    public bool Finish(double duration, bool natural)
    {
        if (ended || !natural || duration <= 0)
            return false;
        ended = true;
        if (duration - position < 1.1 && position > from)
            position = duration;
        Seek(duration);
        double played = 0, edge = 0;
        foreach (var (start, end) in parts.OrderBy(x => x.start))
        {
            played += Math.Max(0, Math.Min(duration, end) - Math.Max(start, edge));
            edge = Math.Max(edge, end);
        }
        return played >= duration * .5;
    }
}
internal partial class Shell
{
    readonly Library db = new(Program.Root);
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(180) };
    List<Song> songs = new();
    List<Song> queue = new(), past = new(), unshuffled = new();
    Song? song;
    bool repeat, shuffle, closing, pendingPlaylistStart;
    MediaPlaybackList? chain;
    MediaPlaybackItem? active;
    Listen listen = new();
    double duration;
    string page = "Home", detail = "", query = "";
    readonly Stack<(string page, string detail)> back = new(), forward = new();
    readonly List<Action> updates = new();
    readonly DispatcherTimer resize = new() { Interval = TimeSpan.FromMilliseconds(160) };
    readonly DispatcherTimer typing = new() { Interval = TimeSpan.FromMilliseconds(220) };
    double Position => player.PlaybackSession.Position.TotalSeconds;
    bool Playing => player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
    partial void LibraryView(ref FrameworkElement? view);
    partial void PlaylistView(ref FrameworkElement? view);
    partial void SettingsView(ref FrameworkElement? view);
    partial void Configure();
    partial void ReloadLists();
    partial void Share();

    partial void Verify();
    void Start()
    {
        if (args.Contains("--smoke"))
        {
            Dispatcher.InvokeAsync(Close, DispatcherPriority.ApplicationIdle);
            return;
        }
        player.Volume = Math.Clamp(db.Get("volume", .36), 0, 1);
        homeLayout = HomeLayout.Read(db);
        LoadLibrary();
        Configure();
        ConnectNavigation();
        ConnectTransfers();
        Closing += (_, e) =>
        {
            if (e.Cancel) return;
            if (importing)
            {
                e.Cancel = true;
                Info(ripping != null ? "Finish or stop the CD rip before closing." : "Wait for the library refresh to finish before closing.");
                return;
            }
            if (!LeaveEditor()) e.Cancel = true;
        };
        resize.Tick += (_, _) => { resize.Stop(); Render(); };
        host.SizeChanged += (_, _) => { resize.Stop(); resize.Start(); };
        typing.Tick += (_, _) => { typing.Stop(); query = search.Text.Trim(); Navigate(query == "" ? "Home" : "Search"); };
        tick.Tick += (_, _) =>
        {
            if (active != null)
            {
                double len = player.PlaybackSession.NaturalDuration.TotalSeconds;
                if (len > 0)
                    duration = len;
                if (Playing)
                {
                    listen.Sample(Position);
                    if (pendingPlaylistStart)
                    {
                        pendingPlaylistStart = false;
                        RecordPlaylistPlay(DateTime.UtcNow.Ticks);
                        if (page == "Home") Render();
                    }
                }
            }
            foreach (var a in updates.ToArray())
                a();
            Share();
        };
        player.MediaFailed += (_, e) => Dispatch(() => { if (active != null) Error(e.ErrorMessage); });
        player.MediaEnded += (_, _) => { var item = active; Dispatch(() => { if (active != null && active == item && queue.Count == 0) End(); }); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Mouse.Captured is SongList list)
            {
                list.CancelDrag();
                EndTransfer();
                e.Handled = true;
                return;
            }
            if (SelectionKey(e))
            {
                e.Handled = true;
                return;
            }
            if (overlay != null)
            {
                if (e.Key == Key.Escape)
                {
                    Dismiss();
                    e.Handled = true;
                }
                return;
            }
            if (DesktopShortcut(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
            {
                e.Handled = true;
                return;
            }
            if (e.OriginalSource is TextBox)
            {
                if (e.Key == Key.Escape)
                {
                    search.Clear();
                    Keyboard.Focus(this);
                    e.Handled = true;
                }
                return;
            }
            if (e.Key == Key.Space || e.Key == Key.MediaPlayPause)
            {
                Toggle();
                e.Handled = true;
            }
            else if (e.Key == Key.MediaNextTrack)
                Next();
            else if (e.Key == Key.MediaPreviousTrack)
                Previous();
            else if (e.Key == Key.Escape)
                Go(-1);
            else if (e.Key == Key.Home)
                Navigate("Home");
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                search.Focus();
                search.SelectAll();
            }
        };
        tick.Start();
        Render();
        Verify();
    }
    void LoadLibrary()
    {
        listening = null;
        LeaveCollection();
        EndTransfer();
        selection = null;
        songs = db.Load();
        song = songs.FirstOrDefault(x => x.Id == song?.Id) ?? (active != null ? song : songs.Where(x => !x.Missing).MaxBy(x => x.Recent));
        ReloadLists();
    }

    void Dispatch(Action action)
    {
        if (!closing)
            Dispatcher.BeginInvoke(new Action(() => { if (!closing) action(); }));
    }
    void Navigate(string target, string key = "")
    {
        if (!LeaveEditor())
            return;
        if (target != "Search" && search.Text != "")
        {
            search.Clear();
            typing.Stop();
            query = "";
        }
        if (target == "Search")
            key = query;
        if (page != target || detail != key)
        {
            if (page != target || target != "Search")
                back.Push((page, detail));
            forward.Clear();
        }
        LeaveCollection();
        selection = null;
        page = target;
        detail = key;
        Render();
    }
    void Go(int dir)
    {
        if (editing != null)
        {
            if (LeaveEditor())
                Render();
            return;
        }
        var stack = dir < 0 ? back : forward;
        if (overlay != null || !stack.TryPop(out var dest))
            return;
        (dir < 0 ? forward : back).Push((page, detail));
        LeaveCollection();
        selection = null;
        (page, detail) = dest;
        query = page == "Search" ? detail : "";
        search.Text = query;
        typing.Stop();
        Render();
    }
    void SearchChanged()
    {
        typing.Stop();
        typing.Start();
    }
    Grid? playerFrame;
    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var node = VisualTreeHelper.GetChild(root, i);
            if (node is T child)
                yield return child;
            foreach (var descendant in Descendants<T>(node))
                yield return descendant;
        }
    }
    // Keep the list, its virtualization containers, focus and scroll offset in place.
    void RefreshPlayer()
    {
        if (page == "Rip") return;
        if (playerFrame == null || page == "Home" || (page == "Stats" && listening == null))
        {
            Render();
            return;
        }
        updates.Clear();
        playerFrame.Children.RemoveAt(0);
        playerFrame.Children.Insert(0, Mini());
        if (selectionBar != null) playerFrame.Children[0].Visibility = Visibility.Hidden;
        foreach (var line in Descendants<TrackLine>(playerFrame))
            line.Mark(song?.Id);
    }
    void Render()
    {
        if (visit != null && (editing != null || page is not ("Album" or "Playlists") || (page == "Playlists" && CurrentMix == null)))
            LeaveCollection();
        tableChoices = null;
        selectionBar = null;
        playlistScroll = null;
        playerFrame = null;
        updateRip = null;
        UpdateHeader();
        updates.Clear();
        host.Children.Clear();
        Background = page is "Now" or "Queue" ? StageFill : BrushOf(Bg);
        FrameworkElement? view = null;
        if (editing != null)
        {
            Place(host, Editor(editing));
            return;
        }
        if (page == "Rip")
        {
            Place(host, RipView());
            return;
        }
        if (page == "Now" && song != null)
            view = FullPlayer(false);
        else if (page == "Queue" && song != null)
            view = FullPlayer(true);
        else
        {
            LibraryView(ref view);
            PlaylistView(ref view);
            SettingsView(ref view);
            view ??= Home();
            var frame = playerFrame = Rows("96", "*");
            Place(frame, Mini());
            Place(frame, view, 1);
            ShowSelectionBar();
            view.Margin = new Thickness(0, 34, 0, 0);
            view = frame;
        }
        Place(host, view);
    }
    void PlayCollection(Song[] tracks, bool shuffled, Mix? playlist = null)
    {
        var available = tracks.Where(s => !s.Missing).ToArray();
        if (available.Length == 0)
        {
            MissingDialog(tracks.DistinctBy(s => s.Id).ToArray(), playlist?.Name ?? tracks.FirstOrDefault()?.Album ?? "");
            return;
        }
        shuffle = shuffled;
        if (!shuffled)
        {
            Play(available, playlist: playlist);
            return;
        }
        // Include track one in the draw and keep the original order for Shuffle off.
        var order = available.ToArray();
        Random.Shared.Shuffle(order);
        if (order.SequenceEqual(available))
        {
            int other = Array.FindIndex(order, track => track != order[0]);
            if (other > 0) (order[0], order[other]) = (order[other], order[0]);
        }
        unshuffled = available.ToList();
        past.Clear();
        queue = order.Skip(1).ToList();
        playingMix = playlist;
        pendingPlaylistStart = playlist != null;
        Open(order[0]);
    }
    void Play(IEnumerable<Song> source, int index = 0, Mix? playlist = null)
    {
        var items = source.ToList();
        if (index < 0 || index >= items.Count)
            return;
        if (items[index].Missing)
        {
            MissingDialog([items[index]], items[index].Title);
            return;
        }
        playingMix = playlist;
        pendingPlaylistStart = playlist != null;
        past = items.Take(index).Where(x => !x.Missing).ToList();
        queue = items.Skip(index + 1).Where(x => !x.Missing).ToList();
        if (shuffle)
            ShuffleQueue();
        Open(items[index]);
    }
    void Open(Song next)
    {
        song = next;
        listen = new();
        duration = song.Seconds;
        active = null;
        chain = null;
        player.Pause();
        player.Source = null;
        if (song.Missing)
        {
            RefreshPlayer();
            MissingDialog([song], song.Title);
            return;
        }
        try
        {
            var list = new MediaPlaybackList();
            active = Item(song);
            list.Items.Add(active);
            chain = list;
            PrepareNext();
            list.CurrentItemChanged += (_, args) =>
            {
                var reason = args.Reason;
                var old = args.OldItem;
                Dispatch(() =>
                {
                    if (list != chain || old == null || old != active)
                        return;
                    if (reason == MediaPlaybackItemChangedReason.EndOfStream)
                        End();
                    else if (reason == MediaPlaybackItemChangedReason.Error)
                        Error("Unable to decode audio.");
                });
            };
            player.Source = list;
            player.Play();
            RefreshPlayer();
        }
        catch (Exception ex) { Error(ex.Message); }
    }
    static MediaPlaybackItem Item(Song s) => new(MediaSource.CreateFromUri(new Uri(s.Path)));
    // The current list is past + song + queue, including duplicates and queue edits.
    Song? NextInList => queue.Count > 0 ? queue[0] : repeat ? past.FirstOrDefault() ?? song : null;

    Song? Advance()
    {
        if (NextInList is not Song next) return null;
        if (song != null) past.Add(song);
        if (queue.Count == 0) (queue, past) = (past, queue);
        queue.RemoveAt(0);
        return next;
    }

    void PlayQueued(int index)
    {
        if ((uint)index >= queue.Count) return;
        if (queue[index].Missing)
        {
            MissingDialog([queue[index]], queue[index].Title);
            return;
        }
        // Jump within the list without discarding its beginning.
        if (song != null) past.Add(song);
        past.AddRange(queue.Take(index));
        var next = queue[index];
        queue.RemoveRange(0, index + 1);
        Open(next);
    }

    void PrepareNext()
    {
        if (chain == null || active == null || song == null)
            return;
        var list = chain.Items;
        int i = list.IndexOf(active);
        if (i < 0)
            return;
        // History lives in past. Bound the native list across long loops.
        while (i-- > 0) list.RemoveAt(0);
        while (list.Count > 1) list.RemoveAt(list.Count - 1);
        if (NextInList is Song next) list.Add(Item(next));
    }
    void End()
    {
        if (song == null || active == null || chain == null)
            return;
        if (listen.Finish(duration, true))
        {
            var utc = DateTime.UtcNow.Ticks;
            if (db.Complete(song.Id, listen.Token, utc))
            {
                var match = songs.FirstOrDefault(x => x.Id == song.Id) ?? song;
                match.Local++;
                listening = null;
                match.Recent = utc;
                RecordPlaylistPlay(utc);
            }
        }
        active = null;
        if (Advance() is Song next)
        {
            song = next;
            duration = song.Seconds;
            listen = new();
            active = chain.CurrentItem;
            if (active == null)
            {
                Open(song);
                return;
            }
            PrepareNext();
        }
        else
        {
            chain = null;
            player.Source = null;
        }
        RefreshPlayer();
    }
    async void Error(string text)
    {
        active = null;
        chain = null;
        player.Source = null;
        RefreshPlayer();
        var failed = song;
        if (failed == null) return;
        var missing = await Availability.Missing([failed], default);
        if (closing || active != null || song != failed || overlay != null) return;
        if (missing.Count > 0)
        {
            failed.Missing = true;
            if (visit != null) UpdateBadge(visit);
            foreach (var line in Descendants<TrackLine>(host)) line.Mark(song.Id);
            MissingDialog([failed], failed.Title);
        }
        else RelocationMessage("Couldn’t play this file", text);
    }
    void Toggle()
    {
        if (active == null)
        {
            if (song != null)
                Open(song);
            else
                Navigate("Settings");
        }
        else if (Playing)
            player.Pause();
        else
            player.Play();
    }
    void Next()
    {
        if (Advance() is Song next)
        {
            Open(next);
            return;
        }
        active = null;
        chain = null;
        player.Source = null;
        RefreshPlayer();
    }
    void Previous()
    {
        if (active != null && Position > 3)
        {
            Seek(0);
            return;
        }
        if (past.Count == 0 && (!repeat || queue.Count == 0))
        {
            if (song != null)
                Open(song);
            return;
        }
        if (song != null)
            queue.Insert(0, song);
        if (past.Count == 0) (queue, past) = (past, queue);
        var s = past[^1];
        past.RemoveAt(past.Count - 1);
        Open(s);
    }
    void Seek(double ratio)
    {
        if (active == null || duration <= 0)
            return;
        double pos = duration * Math.Clamp(ratio, 0, 1);
        if (Playing)
            listen.Sample(Position);
        listen.Seek(pos);
        player.PlaybackSession.Position = TimeSpan.FromSeconds(pos);
    }
    void ShuffleQueue()
    {
        unshuffled = queue.ToList();
        queue = queue.OrderBy(_ => Random.Shared.Next()).ToList();
    }
    void ChangeQueue()
    {
        PrepareNext();
        RefreshPlayer();
    }
    void Shuffle()
    {
        shuffle = !shuffle;
        if (shuffle)
            ShuffleQueue();
        else
            queue = queue.OrderBy(x => unshuffled.IndexOf(x)).ToList();
        ChangeQueue();
    }
}
