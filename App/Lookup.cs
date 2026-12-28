using System.Net.Http;
using System.Threading;
namespace Opal;

internal partial class Shell
{
    void Ids(AlbumEdit album)
    {
        var keys = new[] { "Release ID", "Release group ID", "Album artist ID", "Disc ID" };
        var fields = keys.Select(k => Field(album.Common[k])).ToArray();
        fields[^1].IsReadOnly = album == rip?.Album;
        var body = V();
        for (int i = 0; i < keys.Length; i++)
        {
            body.Children.Add(Space(18));
            body.Children.Add(Labeled(keys[i], fields[i]));
        }
        body.Children.Add(Space(38));
        body.Children.Add(Right(H(ActionButton("Cancel", Dismiss), Gap(12), ActionButton("Save IDs", () =>
        {
            for (int i = 0; i < keys.Length; i++)
                album.Common[keys[i]] = fields[i].Text.Trim();
            Dismiss();
        }, true))));
        Dialog("MusicBrainz IDs", body, 880);
    }
    void ManualSearch(AlbumEdit album, string message = "")
    {
        var artist = Field(album.Common["Album artist"]);
        var title = Field(album.Common["Album"]);
        var code = Field("");
        void Run() => SearchReleases(album, artist.Text.Trim(), title.Text.Trim(), code.Text.Trim());
        foreach (var box in new[] { artist, title, code })
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Run(); } };
        var fields = V(
            Across(Labeled("Artist", artist), Labeled("Album or release ID", title)), Space(24), Labeled("Barcode", code, "Enter a barcode"), Space(55),
            Right(H(ActionButton("Cancel", Dismiss), Gap(12), ActionButton("Search", Run, true))));
        Dialog("Search MusicBrainz", message == "" ? fields : V(T(message, 18, 400, Muted), Space(48), fields), 880, artist);
    }
    void AutoSearch(AlbumEdit album)
    {
        if (rip is { } draft && draft.Album == album)
        {
            Query(album, "Looking up the CD’s disc ID…", ct => musicBrainz.Disc(draft.Disc.Id, ct), results =>
            {
                if (results.Length == 0) ManualSearch(album, "No disc ID match. Try an artist, album or barcode.");
                else ReleasePicker(album, results, "", "", "");
            });
            return;
        }
        var c = album.Common;
        if (Guid.TryParse(c["Release ID"], out _))
            SearchReleases(album, "", c["Release ID"], "");
        else if (c["Barcode"] != "")
            SearchReleases(album, "", "", c["Barcode"]);
        else
            SearchReleases(album, c["Album artist"], c["Album"], "");
    }
    async void Query<TResult>(AlbumEdit album, string description, Func<CancellationToken, Task<TResult>> request, Action<TResult> finish, Action? albumOnly = null)
    {
        Dialog("MusicBrainz", V(T(description, 18, 400, Muted), Space(30), Right(ActionButton("Cancel", Dismiss))), 540);
        using var pending = new CancellationTokenSource();
        lookup = pending;
        try
        {
            var result = await request(pending.Token);
            if (pending.IsCancellationRequested || (album != editing && album != rip?.Album) || closing)
                return;
            Dismiss();
            finish(result);
        }
        catch (Exception e)
        {
            if (pending.IsCancellationRequested || closing)
                return;
            Dismiss();
            bool busy = e is HttpRequestException { StatusCode: System.Net.HttpStatusCode.ServiceUnavailable or System.Net.HttpStatusCode.TooManyRequests };
            string reason = busy ? "The service is busy. Try again in a few minutes." :
                e is OperationCanceledException ? "The request timed out." : e.Message;
            var actions = H(ActionButton("Close", Dismiss), Gap(12));
            if (albumOnly != null && e is HttpRequestException or OperationCanceledException)
            {
                reason = "The CD matched, but MusicBrainz couldn't load the tracks. " + reason +
                    " You can use the album details now and leave the track fields unchanged.";
                actions.Children.Add(ActionButton("Use album details", () => { Dismiss(); albumOnly(); }));
                actions.Children.Add(Gap(12));
            }
            actions.Children.Add(ActionButton("Retry", () => Query(album, description, request, finish, albumOnly), true));
            var message = T(reason, 17, 400, Muted);
            message.TextWrapping = TextWrapping.Wrap;
            Dialog("Lookup unavailable", V(message, Space(24), Right(actions)), 580);
        }
    }
    void FetchCover(AlbumEdit album)
    {
        if (!Guid.TryParse(album.Common["Release ID"], out _))
        {
            Info("Select a MusicBrainz release or enter its release ID first.");
            return;
        }
        Query(album, "Retrieving front cover…", ct => musicBrainz.Cover(album.Common["Release ID"], ct), path =>
        {
            var art = Art(path, 260);
            if (art.Child != null)
            {
                Info("Unable to read this cover.");
                return;
            }
            Dialog("Front cover", V(Center(art), Space(28), Right(H(ActionButton("Cancel", Dismiss), Gap(12),
                ActionButton("Use cover", () => { album.Cover = path; Dismiss(); Render(); }, true)))), 500);
        });
    }
    void SearchReleases(AlbumEdit album, string artist, string title, string code)
    {
        Query(album, "Searching for releases…", ct => musicBrainz.Search(artist, title, code, ct), results =>
        {
            if (results.Length == 0)
                ManualSearch(album, "No match. Try the artist, album or barcode.");
            else
                ReleasePicker(album, results, artist, title, code);
        });
    }
    void ReleasePicker(AlbumEdit album, Edition[] results, string artist, string title, string barcode)
    {
        var a = Field(artist);
        var t = Field(title);
        var b = Field(barcode);
        var form = Cols("*", "16", "*", "16", "*", "16", "a");
        Place(form, Labeled("Artist", a));
        Place(form, Labeled("Album or release ID", t), 0, 2);
        Place(form, Labeled("Barcode", b, "Any barcode"), 0, 4);
        var searchButton = ActionButton("Search", () => SearchReleases(album, a.Text.Trim(), t.Text.Trim(), b.Text.Trim()));
        searchButton.VerticalAlignment = VerticalAlignment.Bottom;
        Place(form, searchButton, 0, 6);
        int selected = 0;
        var rows = V();
        var country = T("", 17, 400, Muted);
        var markers = new List<(Button button, Border radio)>();
        void Mark(int index)
        {
            selected = index;
            country.Text = results[index].Country + "   ·   " + results[index].Date;
            for (int j = 0; j < markers.Count; j++)
            {
                markers[j].button.Background = j == index ? BrushOf(Selected) : Brushes.Transparent;
                markers[j].radio.Child = j == index ? Glyph(49, Accent) : Glyph(50, Muted);
            }
        }
        for (int i = 0; i < results.Length; i++)
        {
            int index = i;
            var r = results[i];
            var grid = Cols("62", "85", "1.25*", "*", "175");
            var radio = new Border();
            Place(grid, radio);
            var file = r.Id == album.Common["Release ID"] ? album.Rows[0].Song.Cover : "";
            if (Guid.TryParse(r.Id, out var id))
            {
                var cached = Path.Combine(Program.Root, "MusicBrainz", SourceRow.Hash("https://coverartarchive.org/release/" + id + "/front-500") + ".jpg");
                if (File.Exists(cached))
                    file = cached;
            }
            Place(grid, Art(file, 68), 0, 1);
            StackPanel TextPair(string upper, string lower)
            {
                var stack = V(T(upper, 19, 500), Space(6), T(lower, 16, 400, Muted));
                stack.ToolTip = upper + "\n" + lower;
                stack.VerticalAlignment = VerticalAlignment.Center;
                return stack;
            }
            Place(grid, Pad(TextPair(r.Title + "   ·   " + r.Artist, r.Variant), 0, 0, 14, 0), 0, 2);
            Place(grid, TextPair(r.Format.Replace("DVD-Video", "DVD") + "  ·  " + r.Count + " tracks", r.Date), 0, 3);
            Place(grid, Right(TextPair(r.Catalog, r.Barcode)), 0, 4);
            var button = Btn(Pad(grid, 0, 0, 16, 0), () => Mark(index), r.Title + " · " + r.Artist + " · " + r.Id, 100, surface: true);
            markers.Add((button, radio));
            rows.Children.Add(button);
            rows.Children.Add(Space(8));
        }
        Mark(0);
        var list = Scroll(rows);
        list.Height = Math.Min(332, Math.Max(130, frame.ActualHeight - 420));
        void Use()
        {
            var pick = results[selected];
            void Apply(Edition r)
            {
                if (album != rip?.Album)
                {
                    album.Apply(r);
                    Render();
                    return;
                }
                var options = r.Tracks.GroupBy(t => t.Disc).Where(g => g.Count() == album.Rows.Length &&
                    (pick.MatchedDisc == 0 || pick.MatchedDisc == g.Key)).ToArray();
                void UseDisc(int number)
                {
                    Dismiss();
                    foreach (var row in album.Rows) row.Song.Disc = (uint)number;
                    album.Apply(r);
                    Render();
                }
                if (options.Length == 0)
                    Info("This release has no matching CD with the same track count.");
                else if (options.Length == 1)
                    UseDisc(options[0].Key);
                else
                {
                    var choices = V();
                    foreach (var g in options)
                        choices.Children.Add(ActionButton($"Disc {g.Key}   ·   {g.First().Title}", () => UseDisc(g.Key)));
                    var list = Scroll(choices);
                    list.MaxHeight = 340;
                    Dialog("Choose a disc", list, 580);
                }
            }
            if (pick.Tracks.Length > 0)
            {
                Dismiss();
                Apply(pick);
            }
            else
                Query(album, "Loading tracks and credits…", ct => musicBrainz.Lookup(pick.Id, ct), Apply,
                    album == rip?.Album && pick.MatchedDisc > 0 ? () =>
                    {
                        album.ApplyAlbumDetails(pick);
                        album.Notice = "Album details only. Check track titles before ripping.";
                        Render();
                    } : null);
        }
        Dialog("MusicBrainz releases", V(form, Space(22), Rule(), Space(18), Pair(T(results.Length == 1 ? "1 release" : results.Length + " releases", 22, 600), country),
            Space(17), list, Space(12), Rule(), Space(18),
            Pair(T("Your local display titles won’t change.", 16, 400, Muted), H(ActionButton("Cancel", Dismiss), Gap(12), ActionButton("Use release", Use, true)))), Math.Min(952, frame.ActualWidth - 50));
    }
}
