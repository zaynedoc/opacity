using Microsoft.Win32;

namespace Opal;

internal static partial class Ui
{
    // Shared brushes update in place so a Windows theme change preserves open editors,
    // playback, keyboard focus, scroll positions and partially filled dialogs.
    internal const string Bg = "Canvas", Ink = "Ink", Muted = "Muted", Accent = "Accent",
        Line = "Line", Selected = "Selected", PanelBg = "Panel", ActiveInk = "ActiveInk",
        InputBg = "InputBg", MenuBg = "MenuBg", MenuHighlight = "MenuHighlight",
        MenuBorder = "MenuBorder", WarningInk = "WarningInk";

    static readonly Dictionary<string, (string Dark, string Light)> palette = new()
    {
        [Bg] = ("#111215", "#F0F2F6"),
        [Ink] = ("#F4F5F8", "#192232"),
        [ActiveInk] = ("#FFFFFF", "#101827"),
        [Muted] = ("#B8BDC7", "#505D70"),
        [Accent] = ("#B7CCFF", "#2957A6"),
        [Line] = ("#353946", "#C9D0DC"),
        [Selected] = ("#29364D", "#DBE7FC"),
        [PanelBg] = ("#232428", "#FFFFFF"),
        [InputBg] = ("#17191D", "#F5F7FB"),
        [MenuBg] = ("#21242B", "#FFFFFF"),
        [MenuHighlight] = ("#343D4D", "#E7EEFB"),
        [MenuBorder] = ("#40444E", "#C2CAD8"),
        [WarningInk] = ("#FFBCB4", "#A12524"),
        ["SearchBox"] = ("#272B34", "#FFFFFF"),
        ["Outline"] = ("#545862", "#A1AABA"),
        ["Dialog"] = ("#1D2025", "#FFFFFF"),
        ["Scrim"] = ("#9905070A", "#66213046"),
        ["Metric"] = ("#3B4251", "#D9E5FC"),
        ["DragBorder"] = ("#9989B6FF", "#994373C0"),
        ["ScrollThumb"] = ("#8792A6", "#6C7A92"),
        ["CaptionHover"] = ("#14FFFFFF", "#140D244C"),
        ["CaptionPressed"] = ("#24FFFFFF", "#240D244C"),
        ["Hover"] = ("#188DA7D6", "#1326529B"),
        ["Pressed"] = ("#328DA7D6", "#2426529B"),
        ["SwitchOff"] = ("#343945", "#687588"),
        ["SwitchThumb"] = ("#F4F5F8", "#FFFFFF"),
        ["FocusRing"] = ("#729DEF", "#2957A6")
    };
    static readonly Dictionary<string, SolidColorBrush> brushes = new();
    public static SolidColorBrush BrushOf(string key)
    {
        if (!brushes.TryGetValue(key, out var brush))
        {
            string hex = palette.TryGetValue(key, out var pair) ? (Light ? pair.Light : pair.Dark) : key;
            brushes[key] = brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
        return brush;
    }

    internal static bool Light { get; private set; }
    internal static readonly LinearGradientBrush CardFill = new(Colors.Transparent, Colors.Transparent, 85);
    internal static readonly LinearGradientBrush QueueFill = new(Colors.Transparent, Colors.Transparent, 90) { Opacity = Shell.QueueCardOpacity };
    internal static readonly RadialGradientBrush StageFill = new(Colors.Transparent, Colors.Transparent)
    {
        Center = new Point(.34, .49), GradientOrigin = new Point(.34, .49), RadiusX = .66, RadiusY = .58
    };
    internal static void ApplyPalette(bool light)
    {
        Light = light;
        foreach (var (key, pair) in palette)
        {
            var brush = BrushOf(key);
            brush.Color = (Color)ColorConverter.ConvertFromString(light ? pair.Light : pair.Dark);
            // Styles can freeze their resources. Keep their copies separate from live brushes.
            Application.Current.Resources[key] = brush.GetAsFrozen();
        }
        void Gradient(GradientBrush brush, string top, string bottom)
        {
            brush.GradientStops[0].Color = (Color)ColorConverter.ConvertFromString(top);
            brush.GradientStops[1].Color = (Color)ColorConverter.ConvertFromString(bottom);
        }
        Gradient(CardFill, light ? "#FFFFFF" : "#27282B", light ? "#FCFDFF" : "#212225");
        Gradient(QueueFill, light ? "#213864" : "#FFFFFF", light ? "#38517A" : "#CDCDCD");
        Gradient(StageFill, light ? "#CADBF5" : "#1E2C41", light ? "#F5F7FA" : "#111215");
    }
}

internal partial class Shell
{
    string themeMode = "Dark";

    static bool WindowsLight()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is int value && value != 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }
    bool UsesLightTheme() => themeMode == "Light" || (themeMode == "System" && WindowsLight());

    void InitTheme()
    {
        var saved = db.Get("theme", "Dark");
        themeMode = saved is "Light" or "System" ? saved : "Dark";
        ApplyPalette(UsesLightTheme());
        SystemEvents.UserPreferenceChanged += WindowsAppearanceChanged;
        Activated += (_, _) => FollowWindows();
        Closed += (_, _) => SystemEvents.UserPreferenceChanged -= WindowsAppearanceChanged;
    }
    void WindowsAppearanceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatch(FollowWindows);
    void FollowWindows()
    {
        if (themeMode != "System") return;
        bool light = WindowsLight();
        if (light != Light) SetAppearance(light);
    }
    void SetAppearance(bool light)
    {
        ApplyPalette(light);
        if (tray?.ContextMenuStrip is { } menu) StyleTray(menu);
    }
    FrameworkElement ThemeControl()
    {
        var group = H();
        void Refresh()
        {
            foreach (Button b in group.Children)
            {
                bool chosen = b.Tag as string == themeMode;
                b.Background = chosen ? BrushOf(Selected) : Brushes.Transparent;
                var label = (TextBlock)b.Content;
                label.Foreground = BrushOf(chosen ? Accent : Muted);
                label.FontWeight = chosen ? FontWeights.SemiBold : FontWeights.Normal;
                System.Windows.Automation.AutomationProperties.SetItemStatus(b, chosen ? "Selected" : "");
            }
        }
        foreach (string mode in new[] { "Light", "Dark", "System" })
        {
            var b = Btn(Center(T(mode, 17)), () =>
            {
                db.Put("theme", mode);
                themeMode = mode;
                SetAppearance(UsesLightTheme());
                Refresh();
            }, mode == "System" ? "Follow Windows app mode" : mode + " theme", 40, 100, true);
            b.Tag = mode;
            group.Children.Add(b);
        }
        Refresh();
        var theme = Box(Pad(group, 3, 3), InputBg, 9);
        theme.BorderThickness = new Thickness(1);
        theme.BorderBrush = BrushOf(Line);
        theme.VerticalAlignment = VerticalAlignment.Center;
        return theme;
    }
}
