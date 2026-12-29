using Avalonia.Automation;
using Avalonia.VisualTree;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    Control? restoreFocus;
    Action? cancelDialog;

    static Grid Pair(Control left, Control right)
    {
        var grid = GridOf("*,Auto");
        grid.ColumnSpacing = 10;
        grid.Put(left);
        grid.Put(right, 1);
        return grid;
    }

    static TextBlock Explanation(string text) => new TextBlock
    {
        Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None
    }.Style("sub");

    static TextBox Field(string label, string value = "", string? hint = null)
    {
        var field = new TextBox { Text = value, PlaceholderText = hint ?? label };
        AutomationProperties.SetName(field, label);
        return field;
    }

    void Dialog(string title, Control body, double width = 480, Control? focus = null, Action? cancel = null)
    {
        if (!Overlay.IsVisible) restoreFocus = FocusManager?.GetFocusedElement() as Control;
        cancelDialog = cancel;
        var close = ButtonOf(Glyph("M4 4 L16 16 M4 16 L16 4", 13), Dismiss, "icon", "Close dialog");
        var box = Panel(new ScrollViewer { Content = Stack(16, Pair(Label(title, 22, true), close), body) }, 22);
        box.MaxWidth = width;
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(box, title);
        Overlay.Child = box;
        Overlay.IsVisible = true;
        foreach (var child in Frame.Children.TakeWhile(c => c != Overlay)) child.IsEnabled = false;
        Dispatcher.UIThread.Post(() =>
        {
            if (Overlay.Child != box) return;
            (focus ?? body.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEnabled) ?? close).Focus(NavigationMethod.Tab);
            if (focus is TextBox input) input.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    void Dismiss()
    {
        if (!Overlay.IsVisible) return;
        var cancel = cancelDialog;
        cancelDialog = null;
        cancel?.Invoke();
        Overlay.Child = null;
        Overlay.IsVisible = false;
        foreach (var child in Frame.Children.TakeWhile(c => c != Overlay)) child.IsEnabled = true;
        if (restoreFocus?.IsAttachedToVisualTree() == true) restoreFocus.Focus(NavigationMethod.Tab);
        restoreFocus = null;
    }

    StackPanel Actions(string label, Action apply, params Control[] extra)
    {
        var row = Line(9, ButtonOf("Cancel", Dismiss, "outline"));
        foreach (var item in extra) row.Children.Add(item);
        row.Children.Add(ButtonOf(label, apply, "major"));
        row.HorizontalAlignment = HorizontalAlignment.Right;
        return row;
    }

    void Prompt(string title, string label, string initial, string submit, Action<string> apply,
        Func<string, string?>? validate = null)
    {
        var input = Field(label, initial);
        var error = Explanation("");
        void Submit()
        {
            var value = input.Text?.Trim() ?? "";
            if (validate?.Invoke(value) is string warning) { error.Text = warning; input.Focus(); return; }
            Dismiss();
            Run(() => apply(value));
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Submit(); } };
        Dialog(title, Stack(9, Label(label), input, error, Actions(submit, Submit)), 490, input);
    }

    int zoom = 75;
    double BodyWidth => Math.Max(850, Bounds.Width * 75 / zoom);
    double BodyHeight => Bounds.Height * 75 / zoom;
    void SetZoom(int value, bool save = true)
    {
        zoom = Math.Clamp(value, 70, 100);
        var scale = zoom / 75d;
        MinWidth = 850 * scale;
        MinHeight = 540 * scale;
        ZoomHost.LayoutTransform = new ScaleTransform(scale, scale);
        if (save)
        {
            Run(() => db.Put("uiScale", zoom));
            ShowPage();
        }
    }
}
