global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Controls.Templates;
global using Avalonia.Input;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Media.Imaging;
global using Avalonia.Threading;
global using Opal;
global using static Opacity.Desktop.Widgets;
using Avalonia.Automation;
using Avalonia.Platform;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;

namespace Opacity.Desktop;

internal static class Widgets
{
    public static T Style<T>(this T view, string names) where T : Control
    {
        foreach (var name in names.Split(' ', StringSplitOptions.RemoveEmptyEntries)) view.Classes.Add(name);
        return view;
    }
    public static Grid GridOf(string columns = "*", string rows = "*") =>
        new() { ColumnDefinitions = new(columns), RowDefinitions = new(rows) };
    public static T Put<T>(this Grid grid, T view, int col = 0, int row = 0) where T : Control
    {
        Grid.SetColumn(view, col);
        Grid.SetRow(view, row);
        grid.Children.Add(view);
        return view;
    }
    public static StackPanel Stack(double gap, params Control[] controls)
    {
        var box = new StackPanel { Spacing = gap };
        foreach (var control in controls) box.Children.Add(control);
        return box;
    }
    public static StackPanel Line(double gap, params Control[] controls)
    {
        var box = Stack(gap, controls);
        box.Orientation = Orientation.Horizontal;
        box.VerticalAlignment = VerticalAlignment.Center;
        return box;
    }
    public static TextBlock Label(string text, double size = 15, bool bold = false, string style = "") =>
        new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeight.Bold :
            style == "sub" ? FontWeight.Normal : FontWeight.Medium }.Style(style);
    public static Border Panel(Control content, double inset = 0) =>
        new Border { Child = content, Padding = new(inset) }.Style("panel");
    public static string Time(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds))
        .ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
    public static Button ButtonOf(object content, Action click, string style = "", string? help = null)
    {
        var button = new Button { Content = content }.Style(style);
        button.Click += (_, _) => click();
        if (help != null)
        {
            ToolTip.SetTip(button, help);
            AutomationProperties.SetName(button, help);
        }
        return button;
    }

    public static Control Glyph(string path, double size = 17)
    {
        var shape = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(path), StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round, StrokeThickness = 1.85, Stretch = Stretch.Uniform,
            Width = size, Height = size
        };
        shape.Bind(Shape.StrokeProperty, shape.GetResourceObservable("Ink"));
        return shape;
    }

    static readonly Dictionary<int, ImageBrush> icons = [];
    public static Border Icon(int index, int size)
    {
        if (!icons.TryGetValue(index, out var brush))
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Opacity.Desktop/Icons/i{index}.png"));
            icons[index] = brush = new ImageBrush(new Bitmap(stream)) { Stretch = Stretch.Uniform };
        }
        return new Border { Width = size, Height = size, OpacityMask = brush }.Style("elapsed");
    }

    public static Border Cover(string? path, int size)
    {
        var view = new Border { ClipToBounds = true, Width = size, Height = size, CornerRadius = new(5) }.Style("cover");
        view.Child = new PathIcon { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (string.IsNullOrEmpty(path) || !System.IO.Path.IsPathFullyQualified(path)) return view;
        var img = new Image { Stretch = Stretch.UniformToFill };
        var layer = GridOf();
        view.Child = layer;
        layer.Put(new PathIcon());
        layer.Put(img);
        int generation = 0;
        view.AttachedToVisualTree += async (_, _) =>
        {
            int key = ++generation;
            await decodes.WaitAsync();
            try
            {
                if (generation != key) return;
                var bitmap = await Task.Run(() =>
                {
                    using var input = File.OpenRead(path);
                    return Bitmap.DecodeToWidth(input, size < 100 ? 104 : Math.Min(960, size * 2));
                });
                if (generation == key) img.Source = bitmap;
                else bitmap.Dispose();
            }
            catch (Exception) { /* A malformed or unavailable cover uses the placeholder. */ }
            finally { decodes.Release(); }
        };
        view.DetachedFromVisualTree += (_, _) =>
        {
            generation++;
            var old = img.Source as Bitmap;
            img.Source = null;
            old?.Dispose();
        };
        return view;
    }
    static readonly SemaphoreSlim decodes = new(2);
}
