using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Opacity.Trial;

internal sealed partial class TrialWindow : Window
{
    readonly Session session = new(Program.Backend, false);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly List<PathIcon> toggles = [];
    readonly Geometry play = Geometry.Parse("M0 0 L14 8 L0 16 Z");
    readonly Geometry pause = Geometry.Parse("M0 0H5V16H0Z M9 0H14V16H9Z");
    bool updating;
    int last = -1;
    int previousVolume = 35;
    string? failure;

    public TrialWindow()
    {
        InitializeComponent();
        session.Seed();
        if (Program.Capture != null) Volume.Value = 0;
        SmallTransport.Content = Transport(false);
        BigTransport.Content = Transport(true);
        LibraryButton.Click += (_, _) => ShowQueue(false);
        Back.Click += (_, _) => ShowQueue(false);
        Current.Click += (_, _) => ShowQueue(true);
        QueueButton.Click += (_, _) => ShowQueue(!Queue.IsVisible);
        OpenQueue.Click += (_, _) => ShowQueue(true);
        Details.Click += (_, _) => ShowDetails(true);
        Done.Click += (_, _) => ShowDetails(false);
        Dark.Click += (_, _) => SetTheme(ThemeVariant.Dark);
        Light.Click += (_, _) => SetTheme(ThemeVariant.Light);
        SystemTheme.Click += (_, _) => SetTheme(ThemeVariant.Default);
        Search.TextChanged += (_, _) => { ShowQueue(false); Filter(); };
        Search.GotFocus += (_, _) => ShowQueue(false);
        Rows.DoubleTapped += (_, _) => PlaySelection(Rows);
        NextTracks.DoubleTapped += (_, _) => PlaySelection(NextTracks);
        KeyDown += OnKey;
        Volume.ValueChanged += (_, _) => Run(() =>
        {
            session.SetVolume((int)Volume.Value);
            Mute.Opacity = session.Volume == 0 ? .4 : 1;
        });
        Mute.Click += (_, _) =>
        {
            if (Volume.Value > 0) { previousVolume = (int)Volume.Value; Volume.Value = 0; }
            else Volume.Value = previousVolume;
        };
        Seek.ValueChanged += (_, _) =>
        {
            if (!updating && session.Started) Run(() => session.Seek(Seek.Value));
        };
        timer.Tick += (_, _) => Run(session.Tick);
        Closed += (_, _) => { timer.Stop(); session.Dispose(); };
        ShowQueue(false);
        Filter();
        Refresh();
        if (Program.Capture != null)
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            Opacity = 0;
            Opened += async (_, _) => await CheckDesktop(Program.Capture);
        }
    }

    void ShowDetails(bool show)
    {
        Overlay.IsVisible = show;
        Body.IsEnabled = !show;
        if (show)
        {
            UpdateReport();
            Done.Focus();
        }
        else Details.Focus();
    }

    int lastReported = -1;
    void UpdateReport()
    {
        lastReported = session.Completed;
        var count = session.Completed == 1 ? "1 listen" : $"{session.Completed} listens";
        var devices = session.Devices.Length == 0 ? "None detected" : string.Join(", ", session.Devices);
        Report.Text = failure ?? $"Audio engine   {session.EngineName}  ·  {count}\nOptical devices   {devices}\n" +
            "Double-click a library track to start a queue of up to nine tracks. Space pauses or resumes.";
    }

    void SetTheme(ThemeVariant theme) => Application.Current!.RequestedThemeVariant = theme;

    StackPanel Transport(bool big)
    {
        var panel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = big ? 24 : 6 };
        void Add(string label, Geometry shape, Action action, bool toggle = false)
        {
            int size = big && toggle ? 26 : 17;
            var icon = new PathIcon { Data = shape, Width = size, Height = size };
            var button = new Button { Content = icon, Padding = new Thickness(0), Width = 36, Height = 36 };
            if (toggle)
            {
                toggles.Add(icon);
                if (big)
                {
                    button.Width = button.Height = 60;
                    button.CornerRadius = new CornerRadius(30);
                    button.Classes.Add("major");
                }
            }
            AutomationProperties.SetName(button, label);
            ToolTip.SetTip(button, label);
            button.Click += (_, _) => Run(action);
            panel.Children.Add(button);
        }
        Add("Previous", Geometry.Parse("M0 0H2V18H0Z M18 0L5 9L18 18Z"), () => session.Start(Math.Max(0, session.Index - 1)));
        Add("Play or pause", play, session.Toggle, true);
        Add("Next", Geometry.Parse("M0 0L13 9L0 18Z M16 0H18V18H16Z"), () =>
        {
            if (session.Index + 1 < session.EndIndex) session.Start(session.Index + 1, advance: true);
            else session.Reset();
        });
        return panel;
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Overlay.IsVisible) ShowDetails(false);
        else if (Overlay.IsVisible) return;
        else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) { Search.Focus(); Search.SelectAll(); }
        else if (e.Key == Key.Escape) { ShowQueue(false); Search.Clear(); Rows.Focus(); }
        else if (e.Key == Key.Enter) PlaySelection(Queue.IsVisible ? NextTracks : Rows);
        else if (e.Key == Key.Space && !Search.IsKeyboardFocusWithin) Run(session.Toggle);
        else return;
        e.Handled = true;
    }

    void PlaySelection(ListBox list)
    {
        if (list.SelectedItem is Track row) Run(() => session.Start(row.Index, advance: list == NextTracks));
    }

    void Filter()
    {
        string query = Search.Text?.Trim() ?? "";
        List<Track> tracks = query == "" ? session.Tracks : session.Tracks.Where(t =>
            t.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            t.Artist.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            t.Album.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        Rows.ItemsSource = tracks;
        Rows.SelectedItem = tracks.Contains(session.Current) ? session.Current : tracks.FirstOrDefault();
        CountLabel.Text = tracks.Count == 1 ? "1 test track" : $"{tracks.Count:N0} test tracks";
    }

    void ShowQueue(bool show)
    {
        Queue.IsVisible = show;
        Library.IsVisible = !show;
        QueueButton.Opacity = show ? 1 : .55;
        LibraryButton.Opacity = show ? .55 : 1;
    }

    void Run(Action action)
    {
        try
        {
            failure = null;
            action();
            Refresh();
        }
        catch (Exception ex)
        {
            timer.Stop();
            session.Stop();
            failure = ex.Message;
            ShowDetails(true);
        }
    }

    void Refresh()
    {
        if (last != session.Index || NextTracks.ItemCount != session.EndIndex - session.Index - 1)
        {
            last = session.Index;
            var row = session.Current;
            MiniTitle.Text = LargeTitle.Text = row.Title;
            MiniArtist.Text = row.Artist;
            LargeArtist.Text = $"{row.Artist}   ·   {row.Album}";
            NextTracks.ItemsSource = session.Tracks.Skip(last + 1).Take(session.EndIndex - last - 1).ToArray();
            Rows.SelectedItem = row;
        }
        if (Overlay.IsVisible && lastReported != session.Completed) UpdateReport();
        if (session.Playing && !timer.IsEnabled) timer.Start();
        if (!session.Playing) timer.Stop();
        foreach (var icon in toggles) icon.Data = session.Playing ? pause : play;
        updating = true;
        try
        {
            Seek.IsEnabled = session.Started;
            MiniSeek.Value = Seek.Value = Math.Clamp(session.Position / session.Duration, 0, 1);
            Elapsed.Text = TimeSpan.FromSeconds(session.Position).ToString(@"m\:ss");
        }
        finally { updating = false; }
    }

    async Task CheckDesktop(string output)
    {
        int result = 1;
        try
        {
            await Task.Delay(500);
            var face = new Typeface(FontFamily).GlyphTypeface;
            Console.WriteLine($"Engine {session.EngineName}, typeface {face.FamilyName}, display scale {RenderScaling}");
            if (face.FamilyName != "Opal Sans") throw new Exception("Missing bundled typeface");
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            void Sample(string state)
            {
                process.Refresh();
                if (OperatingSystem.IsLinux() && File.Exists("/proc/self/smaps_rollup"))
                {
                    var pss = File.ReadLines("/proc/self/smaps_rollup").First(x => x.StartsWith("Pss:"));
                    Console.WriteLine($"{state} {pss}");
                }
                Console.WriteLine($"{state}: working set {process.WorkingSet64 / 1048576d:F1} MiB, managed {GC.GetTotalMemory(false) / 1048576d:F1} MiB");
            }
            Sample("Initial library");
            session.SetVolume(0);
            Run(session.Toggle);
            await Task.Delay(1600);
            if (failure != null || session.Position < .2) throw new Exception(failure ?? "No UI progress");
            Sample("Muted playback");
            session.Reset();
            Refresh();
            Search.Text = "ドラマ";
            await Task.Delay(150);
            if (Rows.ItemCount != 1) throw new Exception("Search failed");
            Search.Clear();
            await Task.Delay(150);
            if (Rows.ItemCount != 5000) throw new Exception("Reset failed");
            int realized = Rows.GetVisualDescendants().OfType<ListBoxItem>().Count();
            if (realized is < 1 or > 100) throw new Exception($"Unexpected realized rows {realized}");
            Console.WriteLine($"PASS search, reset and virtualization ({realized} rows)");
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                SetTheme(theme);
                foreach (int width in new[] { 1000, 1280, 1920 })
                {
                    int height = width == 1920 ? 1080 : 720;
                    Width = width;
                    Height = height;
                    double scale = width == 1280 ? 1.5 : 1;
                    foreach (var name in new[] { "Tracks", "Queue", "Settings" })
                    {
                        ShowQueue(name == "Queue");
                        ShowDetails(name == "Settings");
                        await Task.Delay(130);
                        var surface = (Control)Content!;
                        surface.Measure(new Size(width, height));
                        surface.Arrange(new Rect(0, 0, width, height));
                        using var picture = new RenderTargetBitmap(new PixelSize((int)(width * scale), (int)(height * scale)), new Vector(96 * scale, 96 * scale));
                        picture.Render(surface);
                        picture.Save(Path.Combine(output, $"{theme.Key}-{width}-{name}.png"), PngBitmapEncoderOptions.Default);
                    }
                    ShowDetails(false);
                }
            }
            Console.WriteLine("PASS 18 renders");
            SetTheme(ThemeVariant.Default);
            await Task.Delay(200);
            session.SetVolume(0);
            Run(session.Toggle);
            for (int n = 0; n < 60 && session.Position < .25 && failure == null; n++) await Task.Delay(100);
            if (failure != null || session.Position < .25) throw new Exception(failure ?? "Player did not advance");
            Run(session.Toggle);
            if (!session.Paused || timer.IsEnabled) throw new Exception("UI pause failed");
            Run(session.Toggle);
            await Task.Delay(450);
            if (!session.Playing || failure != null) throw new Exception("UI resume failed");
            Console.WriteLine("PASS muted play, pause and resume. Closing during playback.");
            result = 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); }
        finally { if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.Shutdown(result); }
    }
}
