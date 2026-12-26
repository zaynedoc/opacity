namespace Opal;

internal sealed record HomeLayout(string[] Order, string[] Hidden)
{
    public static readonly HomeLayout Default = new(["Recents", "Artists", "Albums", "Tracks"], []);
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<string> Visible => Order.Except(Hidden);
    public static string Title(string kind) => kind == "Recents" ? kind : "Top " + kind;

    public static HomeLayout Read(Library db)
    {
        string[] legacy = db.Get("ranks", Array.Empty<string>());
        var saved = db.Get("homeLayout", new HomeLayout(["Recents", .. legacy], []));
        var order = (saved.Order ?? []).Intersect(Default.Order).Union(Default.Order).ToArray();
        var hidden = (saved.Hidden ?? []).Intersect(order).ToArray();
        return new(order, hidden.Length == order.Length ? [] : hidden);
    }
}

internal partial class Shell
{
    HomeLayout homeLayout = HomeLayout.Default;

    FrameworkElement Home()
    {
        if (songs.Count == 0) return Empty();
        var sections = homeLayout.Visible.ToArray();
        var content = V();
        int columns = BodyWidth < 1116 ? 2 : 3;
        for (int i = 0; i < sections.Length;)
        {
            if (i > 0) content.Children.Add(Space(26));
            if (sections[i] == "Recents")
            {
                content.Children.Add(Recents());
                i++;
                continue;
            }
            var names = sections.Skip(i).Take(columns).TakeWhile(x => x != "Recents").ToArray();
            var cards = Cols(Enumerable.Range(0, names.Length * 2 - 1).Select(j => j % 2 == 0 ? "*" : "36").ToArray());
            for (int j = 0; j < names.Length; j++) Place(cards, Rank(names[j]), 0, j * 2);
            content.Children.Add(cards);
            i += names.Length;
        }
        return Scroll(content);
    }

    void EditHome()
    {
        var order = homeLayout.Order.ToList();
        var hidden = homeLayout.Hidden.ToHashSet();
        var rows = V();
        void Draw(string? focus = null)
        {
            rows.Children.Clear();
            Button? target = null;
            for (int i = 0; i < order.Count; i++)
            {
                string key = order[i], title = HomeLayout.Title(key);
                bool visible = !hidden.Contains(key);
                void Move(int delta)
                {
                    int pos = order.IndexOf(key);
                    (order[pos], order[pos + delta]) = (order[pos + delta], order[pos]);
                    Draw(key);
                }
                var up = GlyphButton("Move " + title + " up", "M4,12 L10,6 16,12", () => Move(-1), 20, 40);
                var down = GlyphButton("Move " + title + " down", "M4,8 L10,14 16,8", () => Move(1), 20, 40);
                StyleToggle(up, true);
                StyleToggle(down, true);
                up.IsEnabled = i > 0;
                down.IsEnabled = i < order.Count - 1;
                var toggle = Switch("Show " + title, visible, () =>
                {
                    if (!hidden.Add(key)) hidden.Remove(key);
                    Draw(key);
                });
                toggle.IsEnabled = !visible || hidden.Count < order.Count - 1;
                if (focus == key) target = toggle.IsEnabled ? toggle : up.IsEnabled ? up : down;
                var row = Pair(T(title, 19, 500, visible ? Ink : Muted), H(up, down, Gap(22), toggle));
                row.Height = 65;
                if (i > 0) rows.Children.Add(Rule());
                rows.Children.Add(row);
            }
            target?.Focus();
        }
        Draw();
        var reset = Link("Reset layout", () =>
        {
            order = HomeLayout.Default.Order.ToList();
            hidden.Clear();
            Draw();
        });
        var save = ActionButton("Save layout", () =>
        {
            homeLayout = new(order.ToArray(), hidden.ToArray());
            db.Put("homeLayout", homeLayout);
            Dismiss();
            Navigate("Home");
        }, true);
        Dialog("Home layout", V(T("Use the arrows to reorder. Keep at least one section visible.", 17, 400, Muted),
            Space(18), Card(rows, 16), Space(25), Pair(reset, H(ActionButton("Cancel", Dismiss), Gap(12), save))), 580);
    }
}
