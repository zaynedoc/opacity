global using System;
global using System.IO;
global using System.Linq;
global using System.Collections.Generic;
global using System.Threading.Tasks;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Input;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Threading;
global using System.Text.Json;
global using System.Globalization;
global using static Opal.Ui;
using System.Windows.Shell;
using Windows.Media.Core;
using Player = Windows.Media.Playback.MediaPlayer;
namespace Opal;

internal static class Program
{
    public static readonly string Root = Environment.GetEnvironmentVariable("OPACITY_PROFILE") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Opacity");
    [STAThread]
    public static int Main(string[] args)
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
        Directory.CreateDirectory(Root);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => File.AppendAllText(Path.Combine(Root, "failure.log"), e.ExceptionObject + "\n");
        var app = new Application();
        app.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Opacity;component/Styles.xaml", UriKind.Relative));
        int result = app.Run(new Shell(args));
        // WPF returns zero on normal window close even when a diagnostic caught a failure.
        return result != 0 ? result : Environment.ExitCode;
    }
}
internal partial class Shell : Window
{
    readonly Player player = new();
    const double ContentWidth = 1600;
    readonly Grid host = new() { MaxWidth = ContentWidth, Margin = new Thickness(42, 28, 42, 26) };
    const double HeaderHeight = 60;
    readonly Grid frame = Rows("a", "*");
    readonly WindowChrome chrome = new() { GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false, CornerRadius = new CornerRadius(0) };
    readonly Button backButton, forwardButton;
    readonly Button homeButton, libraryButton, statsButton, settingsButton;
    readonly TextBox search = Field("");
    readonly Border searchIcon = MaskedIcon(I(15));
    readonly Grid header = Cols("a", "*", "a");
    readonly string[] args;
    public Shell(string[] a)
    {
        args = a;
        InitTheme();
        Title = "Opacity Wrap";
        Width = Math.Max(1000, Math.Min(1400, SystemParameters.WorkArea.Width * .94));
        Height = Math.Max(720, Math.Min(860, SystemParameters.WorkArea.Height * .94));
        MinWidth = 1000;
        MinHeight = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = BrushOf(Bg);
        Foreground = BrushOf(Ink);
        FontFamily = Face;
        FontSize = 18;
        UseLayoutRounding = true;
        WindowChrome.SetWindowChrome(this, chrome);
        header.Height = HeaderHeight;
        SetScale(db.Get("uiScale", DefaultScale), save: false);
        Place(frame, header);
        Place(frame, host, 1);
        var root = new Grid();
        Place(root, frame);
        // Overlay the frame so zoom and pointer input stay independent of the outline.
        var outline = new Border
        {
            BorderBrush = BrushOf("Outline"), IsHitTestVisible = false, SnapsToDevicePixels = true
        };
        Place(root, outline);
        Content = root;
        void SetOutlineWidth(DpiScale dpi) => outline.BorderThickness = new Thickness(1 / dpi.DpiScaleX);
        SourceInitialized += (_, _) => SetOutlineWidth(VisualTreeHelper.GetDpi(this));
        DpiChanged += (_, e) => SetOutlineWidth(e.NewDpi);
        StateChanged += (_, _) =>
        {
            bool maximized = WindowState == WindowState.Maximized;
            root.Margin = new Thickness(maximized ? 8 : 0);
            outline.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        };
        if (Diagnostic)
        {
            ShowInTaskbar = false;
            Opacity = 0;
            ShowActivated = false;
        }
        homeButton = GlyphButton("Home", "M2,11.5 L12,2.4 Q13,1.6 14,2.4 L24,11.5 M5,8.8 V21 Q5,23 7,23 H10 V15 H16 V23 H19 Q21,23 21,21 V8.8",
            () => Navigate("Home"));
        libraryButton = GlyphButton("Library", "M4,3 H10 L13,6 H22 Q24,6 24,8 V21 Q24,23 22,23 H4 Q2,23 2,21 V5 Q2,3 4,3 Z M8,17 H18",
            () => Navigate("Albums"));
        statsButton = GlyphButton("Listening stats", "M3,22 V15 H7 V22 Z M11,22 V4 H15 V22 Z M19,22 V10 H23 V22 Z", () => Navigate("Stats"));
        settingsButton = GlyphButton("Settings",
            "M10.8,2.2 H15.2 L15.9,4.8 18,6 20.8,5.4 23,9.2 21,11.3 V14.7 L23,16.8 20.8,20.6 18,20 15.9,21.2 15.2,23.8 " +
            "H10.8 L10.1,21.2 8,20 5.2,20.6 3,16.8 5,14.7 V11.3 L3,9.2 5.2,5.4 8,6 10.1,4.8 Z " +
            "M9.4,13 A3.6,3.6 0 1 1 16.6,13 A3.6,3.6 0 1 1 9.4,13 Z", () => Navigate("Settings"));
        backButton = HistoryButton(false);
        forwardButton = HistoryButton(true);
        InitHeader();
        Loaded += (_, _) => Start();
        Closed += (_, _) =>
        {
            closing = true;
            EndTransfer();
            LeaveCollection();
            locating?.Cancel();
            tick.Stop();
            resize.Stop();
            typing.Stop();
            player.Pause();
            player.Source = null;
            player.Dispose();
            presence.Dispose();
        };
    }
    void InitHeader()
    {
        ripButton = GlyphButton("Rip CD", "M9.2,11.4 L13,15.2 16.8,11.4 M2.5,13 A10.5,10.5 0 1 1 23.5,13 A10.5,10.5 0 1 1 2.5,13 Z",
            OpenDisc);
        var left = H(homeButton, Gap(4), libraryButton, Gap(4), statsButton, Gap(4), settingsButton, Gap(4), ripButton);
        // Match the top inset and keep the search group in its existing position.
        double inset = (HeaderHeight - homeButton.Width) / 2;
        left.Margin = new Thickness(inset, 0, 36 - inset, 0);
        Place(header, left);

        var shell = Cols("40", "*");
        Place(shell, searchIcon);
        Place(shell, search, 0, 1);
        var hint = T("Search library", 18, 400, Muted);
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(4, 0, 0, 0);
        Place(shell, hint, 0, 1);
        var box = Box(shell, "SearchBox", 11, height: 46);
        box.Padding = new Thickness(8, 0, 8, 0);
        box.BorderThickness = new Thickness(1);
        box.BorderBrush = BrushOf(Line);
        search.GotKeyboardFocus += (_, _) => { box.BorderBrush = BrushOf(Accent); UpdateSearchIcon(); };
        search.LostKeyboardFocus += (_, _) => { box.BorderBrush = BrushOf(Line); UpdateSearchIcon(); };
        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; SearchChanged(); };

        // Only the text field shrinks when the window is narrow or the UI is enlarged.
        var middle = Cols("a", "a", "12", "*");
        middle.MaxWidth = 580;
        middle.VerticalAlignment = VerticalAlignment.Center;
        Place(middle, backButton);
        Place(middle, forwardButton, 0, 1);
        Place(middle, box, 0, 3);
        Place(header, middle, 0, 1);

        var minimize = CaptionButton("Minimize", "M2,9 H16", () => WindowState = WindowState.Minimized);
        var maximize = CaptionButton("Maximize", "M2,2 H16 V16 H2 Z",
            () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        var close = CaptionButton("Close", "M2,2 L16,16 M16,2 L2,16", Close, close: true);
        var right = H(minimize, maximize, close);
        right.Margin = new Thickness(20, 0, 0, 0);
        Place(header, right, 0, 2);

        foreach (var element in new FrameworkElement[] { homeButton, libraryButton, statsButton, settingsButton, ripButton,
            backButton, forwardButton, box, minimize, maximize, close })
            WindowChrome.SetIsHitTestVisibleInChrome(element, true);

        // Preserve the resize edges in a restored window. When maximized, the
        // upper-right screen pixel belongs to Close.
        var topEdge = new Border { Background = Brushes.Transparent, Height = 4, VerticalAlignment = VerticalAlignment.Top };
        var rightEdge = new Border { Background = Brushes.Transparent, Width = 4, HorizontalAlignment = HorizontalAlignment.Right };
        Place(header, topEdge, 0, 2);
        Place(header, rightEdge, 0, 2);
        StateChanged += (_, _) =>
        {
            bool expanded = WindowState == WindowState.Maximized;
            topEdge.Visibility = rightEdge.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            ((System.Windows.Shapes.Path)maximize.Content).Data = Geometry.Parse(expanded
                ? "M2,6 H12 V16 H2 Z M6,6 V2 H16 V12 H12" : "M2,2 H16 V16 H2 Z");
            string label = expanded ? "Restore" : "Maximize";
            maximize.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(maximize, label);
        };
    }
    void UpdateSearchIcon()
    {
        bool active = search.IsKeyboardFocusWithin || page is "Search" or "Matches";
        searchIcon.Background = BrushOf(active ? ActiveInk : Ink);
        searchIcon.Opacity = active ? 1 : .4;
    }
    void UpdateHeader()
    {
        backButton.IsEnabled = editing != null || back.Count > 0;
        forwardButton.IsEnabled = editing == null && forward.Count > 0;
        StyleToggle(statsButton, page == "Stats");
        StyleToggle(ripButton, page == "Rip" || ripping != null);
        ripButton.ToolTip = ripping == null ? "Rip CD" : "Ripping CD · Show progress";
        StyleToggle(homeButton, page == "Home" && editing == null);
        StyleToggle(libraryButton, editing != null || page == "Album" || tabs.Contains(page));
        StyleToggle(settingsButton, page == "Settings" && editing == null);
        UpdateSearchIcon();
    }
    void Info(string message) => MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
}
