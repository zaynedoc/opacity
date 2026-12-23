namespace Opal;

internal static class Ui
{
    internal const string Bg = "#111215", Ink = "#F4F5F8", Muted = "#B8BDC7", Accent = "#B7CCFF", Line = "#353946", Selected = "#29364D", PanelBg = "#232428";
    public static FontFamily Face = new(new Uri("pack://application:,,,/"), "./Assets/#Opal Sans, Yu Gothic UI, Segoe UI");
    static readonly Dictionary<string, SolidColorBrush> colors = new();
    public static SolidColorBrush BrushOf(string color)
    {
        if (colors.TryGetValue(color, out var br))
            return br;
        br = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        br.Freeze();
        return colors[color] = br;
    }
    public static TextBlock T(string s, double size = 18, int weight = 400, string color = Ink) => new() { Text = s, Foreground = BrushOf(color), FontFamily = Face, FontWeight = FontWeight.FromOpenTypeWeight(weight), FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    public static TextBox Field(string text) => new() { Text = text, Foreground = BrushOf(Ink), CaretBrush = BrushOf(Ink), FontFamily = Face, FontSize = 18, BorderThickness = new Thickness(0), Padding = new Thickness(2), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center };
    static readonly Dictionary<string, BitmapImage> cache = new();
    public static BitmapImage Resource(string file)
    {
        if (cache.TryGetValue(file, out var value))
            return value;
        var bmp = new BitmapImage(new Uri("pack://application:,,,/Assets/" + file + ".png"));
        bmp.Freeze();
        return cache[file] = bmp;
    }
    public static Image I(int id)
    {
        var bmp = Resource("i" + id);
        return new Image { Source = bmp, Width = bmp.PixelWidth / 3.0, Height = bmp.PixelHeight / 3.0, Stretch = Stretch.Uniform };
    }
    static GridLength Unit(string s) => s == "a" ? GridLength.Auto : s.EndsWith('*') ? new GridLength(s == "*" ? 1 : double.Parse(s[..^1], CultureInfo.InvariantCulture), GridUnitType.Star) : new GridLength(double.Parse(s, CultureInfo.InvariantCulture));
    public static Grid Cols(params string[] sizes)
    {
        var g = new Grid();
        foreach (var s in sizes)
            g.ColumnDefinitions.Add(new()
            {
                Width = Unit(s)
            });
        return g;
    }
    public static Grid Rows(params string[] sizes)
    {
        var g = new Grid();
        foreach (var s in sizes)
            g.RowDefinitions.Add(new()
            {
                Height = Unit(s)
            });
        return g;
    }
    public static void Place(Grid g, UIElement el, int row = 0, int col = 0)
    {
        Grid.SetRow(el, row);
        Grid.SetColumn(el, col);
        g.Children.Add(el);
    }
    public static StackPanel H(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var i in items)
            p.Children.Add(i);
        return p;
    }
    public static StackPanel V(params UIElement[] items)
    {
        var p = new StackPanel();
        foreach (var i in items)
            p.Children.Add(i);
        return p;
    }
    public static Border Gap(double w, double h = 0) => new() { Width = w, Height = h };
    public static Border Space(double h) => Gap(0, h);
    public static Border Pad(UIElement e, double x, double y) => new() { Child = e, Padding = new Thickness(x, y, x, y) };
    public static Border Pad(UIElement e, double l, double t, double r, double b) => new() { Child = e, Padding = new Thickness(l, t, r, b) };
    public static Border Box(UIElement? el, string color = PanelBg, double radius = 15, double width = double.NaN, double height = double.NaN) => new() { Child = el, CornerRadius = new CornerRadius(radius), Background = BrushOf(color), Width = width, Height = height };
    public static Border Card(UIElement el, double pad = 28)
    {
        var c = Box(el);
        c.Padding = new Thickness(pad);
        c.Background = new LinearGradientBrush(Color.FromRgb(39, 40, 43), Color.FromRgb(33, 34, 37), 85);
        return c;
    }
    // The invoking button is available while its command constructs a popup.
    internal static Button? Invoker
    {
        get; private set;
    }
    public static Button Btn(UIElement child, Action action, string? hint = null, double height = double.NaN, double width = double.NaN, bool surface = false)
    {
        var b = new Button { Content = child, Height = height, Width = width, ToolTip = hint, BorderThickness = new Thickness(0), Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        if (hint != null)
            System.Windows.Automation.AutomationProperties.SetName(b, hint);
        if (surface)
            b.Style = (Style)Application.Current.FindResource("SurfaceButton");
        b.Click += (_, _) =>
        {
            var previous = Invoker;
            Invoker = b;
            try
            {
                action();
            }
            finally { Invoker = previous; }
        };
        return b;
    }
    static readonly Dictionary<BitmapSource, ImageBrush> iconMasks = new();

    // Both Shuffle exports have 78% opacity baked in. Normalize once per icon
    // so only the toggle state controls brightness, preserving antialiased edges.
    static ImageBrush IconMask(BitmapSource source)
    {
        if (iconMasks.TryGetValue(source, out var mask)) return mask;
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
        return iconMasks[original] = mask;
    }

    public static Border MaskedIcon(Image icon) => new()
    {
        Width = icon.Width, Height = icon.Height,
        OpacityMask = IconMask((BitmapSource)icon.Source),
        RenderTransformOrigin = icon.RenderTransformOrigin,
        RenderTransform = icon.RenderTransform
    };
    public static void StyleToggle(Button button, bool active)
    {
        if (button.Content is Image icon)
        {
            var glyph = MaskedIcon(icon);
            glyph.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
            button.Content = glyph;
        }
        button.Style = (Style)Application.Current.FindResource(active ? "IconActive" : "IconAction");
    }

    public static Button IconButton(int id, string tip, Action a, double w = 44)
    {
        // The exported previous arrow has a disabled opacity baked into the artwork.
        var i = I(id == 26 ? 27 : id);
        if (id == 26)
        {
            i.RenderTransformOrigin = new Point(.5, .5);
            i.RenderTransform = new ScaleTransform(-1, 1);
        }
        var button = Btn(i, a, tip, Math.Max(w, i.Height), Math.Max(w, i.Width));
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        if (id == 30)
            button.Style = (Style)Application.Current.FindResource("RoundButton");
        else if (id is 21 or 25 or 37) // dialog close, browse albums, overflow menus
            StyleToggle(button, false);
        else if (id is 26 or 27) // available navigation arrows are bright
            StyleToggle(button, true);
        return button;
    }
    public static Button ActionButton(string text, Action a, bool white = false, int id = 0)
    {
        var label = T(text, 18, white ? 600 : 400, white ? Bg : Ink);
        UIElement content = label;
        if (id != 0)
        {
            var glyph = MaskedIcon(I(id));
            glyph.Style = (Style)Application.Current.FindResource("ActionGlyph");
            content = H(glyph, Gap(9), label);
        }
        var b = Btn(content, a, null, 45, surface: true);
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Padding = new Thickness(id == 0 ? 19 : 15, 0, id == 0 ? 19 : 15, 0);
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.BorderBrush = BrushOf(white ? Ink : Line);
        b.BorderThickness = new Thickness(1);
        if (white)
            b.Background = BrushOf(Ink);
        return b;
    }
}
