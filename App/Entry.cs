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
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]
namespace Opal;

internal static class Program
{
    public static readonly string Root = Environment.GetEnvironmentVariable("OPACITY_PROFILE") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Opacity");
    [STAThread]
    public static int Main(string[] args)
    {
        Directory.CreateDirectory(Root);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => File.AppendAllText(Path.Combine(Root, "failure.log"), e.ExceptionObject + "\n");
        var app = new Application();
        app.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Opacity;component/Styles.xaml", UriKind.Relative));
        return app.Run(new Shell(args));
    }
}
internal partial class Shell : Window
{
    readonly Player player = new();
    readonly Grid host = new() { MaxWidth = 1420, Margin = new Thickness(48, 48, 48, 38) };
    readonly TextBox search = Field("");
    readonly Grid header = new() { Height = 84 };
    readonly string[] args;
    public Shell(string[] a)
    {
        args = a;
        Title = "Opacity Wrap";
        Width = Math.Max(1000, Math.Min(1640, SystemParameters.WorkArea.Width * .94));
        Height = Math.Max(720, Math.Min(1040, SystemParameters.WorkArea.Height * .94));
        MinWidth = 1000;
        MinHeight = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = BrushOf(Bg);
        Foreground = BrushOf(Ink);
        FontFamily = Face;
        FontSize = 18;
        Icon = Resource("Mark");
        UseLayoutRounding = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 72, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false, CornerRadius = new CornerRadius(0) });
        var frame = Rows("84", "*");
        Place(frame, header);
        Place(frame, host, 1);
        Content = frame;
        StateChanged += (_, _) => frame.Margin = new Thickness(WindowState == WindowState.Maximized ? 8 : 0);
        if (Environment.GetEnvironmentVariable("OPACITY_PROFILE") != null && a.Any(x => x is "--capture" or "--smoke" or "--check-player" or "--check-repeat"))
        {
            ShowInTaskbar = false;
            Opacity = 0;
            ShowActivated = false;
        }
        InitHeader();
        Loaded += (_, _) => Start();
        Closed += (_, _) => player.Dispose();
    }
    void InitHeader()
    {
        var left = H(IconButton(12, "Back", () => Go(-1), 44), IconButton(13, "Forward", () => Go(1), 44),
            Pad(Box(null, "#343740", 0, 2, 22), 6, 0, 10, 0), Btn(H(I(14), Pad(T("Library", 18, 500), 7, 0)), () => Navigate("Albums"), "Library", 40));
        left.HorizontalAlignment = HorizontalAlignment.Left;
        left.Margin = new Thickness(22, 0, 0, 0);
        var right = H(ActionButton("Rip CD", () => Info("CD ripping is planned for the next build."), false, 16),
           Pad(ActionButton("Edit Layout", () => LayoutMenu(), false, 17), 12, 0, 6, 0), IconButton(18, "Settings", () => Navigate("Settings"), 48),
           Gap(20), IconButton(19, "Minimize", () => WindowState = WindowState.Minimized, 46),
           IconButton(20, "Maximize or restore", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, 46),
           IconButton(21, "Close", Close, 46));
        right.HorizontalAlignment = HorizontalAlignment.Right;
        right.Margin = new Thickness(0, 0, 6, 0);
        var shell = Cols("40", "*");
        Place(shell, I(15));
        Place(shell, search, 0, 1);
        var hint = T("Search library", 18, 400, Muted);
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(4, 0, 0, 0);
        Place(shell, hint, 0, 1);
        var box = Box(shell, "#272B34", 11, 480, 46);
        box.Padding = new Thickness(8, 0, 8, 0);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        box.BorderThickness = new Thickness(1);
        box.BorderBrush = BrushOf(Line);
        search.GotKeyboardFocus += (_, _) => box.BorderBrush = BrushOf(Accent);
        search.LostKeyboardFocus += (_, _) => box.BorderBrush = BrushOf(Line);
        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; SearchChanged(); };
        foreach (var el in new FrameworkElement[] { left, box, right })
        {
            WindowChrome.SetIsHitTestVisibleInChrome(el, true);
            Place(header, el);
        }
        void FitSearch(object sender, SizeChangedEventArgs e)
        {
            double start = left.ActualWidth + left.Margin.Left + 20;
            double end = header.ActualWidth - right.ActualWidth - right.Margin.Right - 20;
            box.Width = Math.Clamp(end - start, 150, 480);
            double x = Math.Max(start, Math.Min((header.ActualWidth - box.Width) / 2, end - box.Width));
            box.Margin = new Thickness(x, 0, 0, 0);
        }
        header.SizeChanged += FitSearch;
        left.SizeChanged += FitSearch;
        right.SizeChanged += FitSearch;
    }
    void Info(string message) => MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
}
