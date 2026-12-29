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
