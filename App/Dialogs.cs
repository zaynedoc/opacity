namespace Opal;

internal partial class Shell
{
    Border? overlay;
    void Dismiss()
    {
        if (overlay == null)
            return;
        locating?.Cancel();
        locating = null;
        lookup?.Cancel();
        lookup = null;
        frame.Children.Remove(overlay);
        overlay = null;
        header.IsHitTestVisible = host.IsHitTestVisible = true;
        Keyboard.Focus(this);
        if (visit is { Deferred: true } current)
            Dispatch(() => NotifyUnavailable(current));
    }
    static Border Rule() => Box(null, Line, 0, double.NaN, 1);
    static Border Input(TextBox input, string hint, bool icon = false)
    {
        var frame = Cols(icon ? "38" : "0", "*");
        if (icon)
            Place(frame, Glyph(15, Muted));
        var label = T(hint, 17, 400, Muted);
        label.IsHitTestVisible = false;
        void Update() => label.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        Update();
        input.TextChanged += (_, _) => Update();
        Place(frame, label, 0, 1);
        Place(frame, input, 0, 1);
        var box = Box(frame, InputBg, 8, double.NaN, 46);
        box.Padding = new Thickness(13, 0, 13, 0);
        box.BorderThickness = new Thickness(1);
        box.BorderBrush = BrushOf(Line);
        input.GotKeyboardFocus += (_, _) => box.BorderBrush = BrushOf(Accent);
        input.LostKeyboardFocus += (_, _) => box.BorderBrush = BrushOf(Line);
        return box;
    }
    void Dialog(string title, UIElement content, double width = 438, TextBox? focus = null)
    {
        EndTransfer();
        if (copyResult != null) frame.Children.Remove(copyResult);
        Dismiss();
        header.IsHitTestVisible = host.IsHitTestVisible = false;
        var heading = Pair(T(title, width > 500 ? 28 : 26, 700), IconButton(21, "Close dialog", Dismiss, 36));
        int pad = width > 500 ? 30 : 24;
        var card = Box(V(heading, Space(width > 500 ? 18 : 43), content), "Dialog", 16, width);
        card.Padding = new Thickness(pad, 25, pad, 28);
        card.BorderBrush = BrushOf(Line);
        card.BorderThickness = new Thickness(1);
        card.VerticalAlignment = VerticalAlignment.Center;
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 45, ShadowDepth = 10, Opacity = .42 };
        var layer = Box(card, "Scrim", 0);
        Grid.SetRowSpan(layer, 2);
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        layer.MouseDown += (_, e) => { if (e.OriginalSource == layer) Dismiss(); };
        overlay = layer;
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(layer, true);
        Place(frame, layer);
        if (focus != null)
        {
            focus.Focus();
            focus.SelectAll();
        }
        else
            layer.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
    static FrameworkElement Right(FrameworkElement child)
    {
        child.HorizontalAlignment = HorizontalAlignment.Right;
        return child;
    }
    void Prompt(string title, string label, string initial, string hint, string action, Action<string> save, Func<string, bool>? valid = null)
    {
        var field = Field(initial);
        field.MaxLength = 256;
        var feedback = T("", 15, 400, WarningInk);
        void Submit()
        {
            string text = field.Text.Trim();
            if (!(valid?.Invoke(text) ?? text.Length > 0))
            {
                feedback.Text = "Check the " + label.ToLowerInvariant() + " and try again.";
                return;
            }
            Dismiss();
            save(text);
        }
        field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Submit(); } };
        Dialog(title, V(T(label, 16, 500, Muted), Space(8), Input(field, hint), Pad(feedback, 0, 6, 0, 18),
            Right(H(ActionButton("Cancel", Dismiss), Gap(12), ActionButton(action, Submit, true)))), 438, field);
    }
}
