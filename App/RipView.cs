using System.Threading;

namespace Opal;

internal partial class Shell
{
    Button ripButton = null!;
    DiscRip? rip;
    bool scanning, finalizing;
    string drive = "", discMessage = "";
    CancellationTokenSource? ripping;
    RipProgress? ripProgress;
    Action<RipProgress>? updateRip;
    (Song Song, string Folder)? completedRip;

    void OpenDisc()
    {
        bool alreadyHere = page == "Rip";
        Navigate("Rip");
        if (page != "Rip") return;
        if (rip == null || (alreadyHere && completedRip != null)) ScanDisc();
        else if (completedRip != null) RipComplete(rip);
    }

    async void ScanDisc(string selected = "")
    {
        if (scanning || ripping != null) return;
        if (rip != null && completedRip == null && MessageBox.Show(this, "Discard your CD edits and rescan?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        scanning = true;
        rip = null;
        completedRip = null;
        ripProgress = null;
        discMessage = "Looking for an audio CD…";
        Render();
        try
        {
            var drives = await Task.Run(OpticalDrive.Drives);
            drive = drives.Contains(selected) ? selected : drives.Contains(drive) ? drive : drives.FirstOrDefault() ?? "";
            if (drive == "")
            {
                discMessage = "";
                return;
            }
            var toc = await Task.Run(() =>
            {
                using var source = new OpticalDrive(drive);
                return source.ReadTable();
            });
            if (closing) return;
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (music == "") music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");
            rip = new(drive, toc, db.Get("ripRoot", music), db.Get("ripFormat", "FLAC"));
        }
        catch (Exception e) { discMessage = "Insert an audio CD and rescan. " + e.Message; }
        finally
        {
            scanning = false;
            if (!closing && page == "Rip") Render();
        }
    }

    void DrivesMenu()
    {
        try
        {
            var items = OpticalDrive.Drives().Select(d => ($"Scan drive {d}", (Action)(() => ScanDisc(d)))).ToList();
            items.Add(("Rescan", () => ScanDisc()));
            Menu(items.ToArray());
        }
        catch (Exception e) { Info(e.Message); }
    }

    FrameworkElement RipView()
    {
        updateRip = null;
        if (rip != null)
            return ripProgress != null ? ProgressView(rip, ripProgress) : Editor(rip.Album, rip);
        var panel = V(Center(T(scanning ? "Scanning…" : drive == "" ? "No optical drive found" : $"Drive {drive}", 28, 600)));
        if (discMessage.Length > 0)
        {
            var message = Center(T(discMessage, 19, 400, Muted));
            message.TextWrapping = TextWrapping.Wrap;
            message.TextAlignment = TextAlignment.Center;
            panel.Children.Add(Space(12));
            panel.Children.Add(message);
        }
        if (!scanning)
        {
            panel.Children.Add(Space(26));
            var buttons = H(ActionButton("Rescan", () => ScanDisc(), true));
            if (drive != "")
            {
                buttons.Children.Add(Gap(14));
                buttons.Children.Add(ActionButton("Choose drive", DrivesMenu));
            }
            panel.Children.Add(Center(buttons));
        }
        panel.VerticalAlignment = VerticalAlignment.Center;
        return FillBelow(T("Rip CD", 36, 700), Card(panel), 25);
    }

    FrameworkElement DiscHeading(DiscRip draft, bool busy)
    {
        var source = H(Glyph(16, Muted), Gap(10), T($"Audio CD ({draft.Drive})", 18, 400, Muted));
        return H(T(busy ? "Ripping CD" : "Rip CD", 36, 700), Gap(22),
            busy ? source : Btn(Pad(source, 6, 0), DrivesMenu, "Choose drive or rescan", 44));
    }

    static void ShowFolder(TextBlock text, string folder)
    {
        var parts = folder.Split(Path.DirectorySeparatorChar);
        text.Text = string.Join("  /  ", parts.TakeLast(3));
        text.ToolTip = folder;
    }

    FrameworkElement RipFooter(DiscRip draft, TextBlock destination, Button start)
    {
        void ChooseFolder()
        {
            var pick = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the music folder", InitialDirectory = draft.Root };
            if (pick.ShowDialog(this) != true) return;
            draft.Root = pick.FolderName;
            db.Put("ripRoot", draft.Root);
            ShowFolder(destination, draft.Folder);
        }
        void ChooseFormat(string format)
        {
            draft.Format = format;
            db.Put("ripFormat", format);
            Render();
        }
        var format = Btn(H(T(draft.Format), Gap(15), Glyph(51)), () =>
            Menu(("FLAC", () => ChooseFormat("FLAC")), ("WAV", () => ChooseFormat("WAV"))), "Audio format", 45, 110, true);
        format.BorderBrush = BrushOf(Line);
        format.BorderThickness = new Thickness(1);
        format.HorizontalContentAlignment = HorizontalAlignment.Center;
        destination.MaxWidth = Math.Max(140, BodyWidth - 604);
        return Pair(H(T("Save to", 17, 400, Muted), Gap(16), destination, Gap(16), Link("Change folder", ChooseFolder)),
            H(format, Gap(16), start));
    }

    async void StartRip(DiscRip draft)
    {
        if (importing || draft != rip || draft.Picks.Length == 0) return;
        using var cancel = new CancellationTokenSource();
        ripping = cancel;
        importing = true;
        ripProgress = new(0, 0, 0, "Reading");
        Render();
        void Update(RipProgress current)
        {
            ripProgress = current;
            if (page == "Rip") updateRip?.Invoke(current);
        }
        IProgress<RipProgress> progress = new Progress<RipProgress>(p =>
        {
            if (ripping == cancel && !finalizing && !cancel.IsCancellationRequested) Update(p);
        });
        RipResult? saved = null;
        try
        {
            saved = await Task.Run(() =>
            {
                using var source = new OpticalDrive(draft.Drive);
                return draft.Run(source, cancel.Token, progress.Report);
            });
            finalizing = true;
            Update(new(draft.Picks.Length, 1, 1, "Adding to library…"));
            await Task.Run(() => db.Import("", false, saved.Folder, _ => {}, saved.Titles));
            LoadLibrary();
            var first = songs.First(s => saved.Titles.ContainsKey(s.Path));
            completedRip = (first, saved.Folder);
            Update(new(draft.Picks.Length, 1, 1, "Rip complete"));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception e)
        {
            Info(saved == null ? "Ripping stopped. " + e.Message :
                $"Audio saved to {saved.Folder}. Add that folder to the library to retry the import.\n\n{e.Message}");
        }
        finally
        {
            ripping = null;
            importing = finalizing = false;
            if (completedRip == null) ripProgress = null;
            Render();
            if (page == "Rip" && completedRip != null) RipComplete(draft);
        }
    }

    void RipComplete(DiscRip draft)
    {
        if (completedRip is not { } result) return;
        var s = result.Song;
        void Finish(bool open)
        {
            Dismiss();
            completedRip = null;
            rip = null;
            ripProgress = null;
            discMessage = "Insert another audio CD and rescan.";
            Navigate(open ? "Album" : "Home", open ? s.AlbumKey : "");
        }
        var info = Cols("118", "*");
        Place(info, Art(s.Cover, 96, 6));
        var folder = T("", 18, 400, Muted);
        ShowFolder(folder, result.Folder);
        int count = draft.Picks.Length;
        folder.Text = $"{count} {draft.Format} {(count == 1 ? "file" : "files")} saved to " + folder.Text;
        var labels = V(T(s.Album + "   ·   " + s.AlbumArtist, 22, 600), Space(9), folder);
        labels.VerticalAlignment = VerticalAlignment.Center;
        Place(info, labels, 0, 1);
        var buttons = H(ActionButton("Done", () => Finish(false)), Gap(12), ActionButton("View album", () => Finish(true), true));
        var actions = assets.ApplicationId == "" ? Right(buttons) :
            Pair(LeftAligned(Link("Discord artwork", () => EditDiscordArtwork(Mapping.For(s), s, () => RipComplete(draft)))), buttons);
        Dialog("Rip complete", V(Space(16), info, Space(36), actions), Math.Min(808, BodyWidth - 32));
    }
}
