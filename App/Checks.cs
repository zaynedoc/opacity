namespace Opal;

internal partial class Shell
{
    partial void VisualCheck();
    internal static void WriteSilence(string path, int seconds)
    {
        using var file = new BinaryWriter(new FileStream(path, FileMode.CreateNew));
        int length = 44100 * 4 * seconds;
        file.Write("RIFF"u8);
        file.Write(length + 36);
        file.Write("WAVEfmt "u8);
        file.Write(16); file.Write((short)1); file.Write((short)2);
        file.Write(44100); file.Write(44100 * 4); file.Write((short)4); file.Write((short)16);
        file.Write("data"u8);
        file.Write(length);
        file.BaseStream.SetLength(file.BaseStream.Position + length);
    }

    async partial void Verify()
    {
        if (Environment.GetEnvironmentVariable("OPACITY_PROFILE") == null)
            return;
        if (args.Contains("--check-close"))
        {
            var log = Path.Combine(Program.Root, "close.txt");
            try
            {
                // A disposable silent fixture tests real playback without touching the music library.
                var path = Path.Combine(Directory.CreateDirectory(Path.Combine(Program.Root, "audio")).FullName, $"close-{Guid.NewGuid():N}.wav");
                WriteSilence(path, 20);
                db.Put("tray", true); // Profiles upgraded from the old app must also exit.
                db.Import("", false, Path.GetDirectoryName(path)!, _ => {});
                LoadLibrary();
                player.IsMuted = true;
                Play([songs.Single(s => s.Path == path)]);
                for (int i = 0; i < 100 && (!Playing || Position < .1); i++) await Task.Delay(100);
                if (!Playing || Position < .1) throw new InvalidOperationException("Silent playback did not start.");
                File.WriteAllText(log, "PASS playing before close with legacy tray=true\n");
                Closed += (_, _) => File.AppendAllText(log, "PASS window closed\n");
                var close = Descendants<Button>(header).Single(b => b.ToolTip as string == "Close");
                close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, close));
            }
            catch (Exception ex)
            {
                File.AppendAllText(log, ex + "\n");
                Environment.ExitCode = 1;
                Close();
            }
            return;
        }
        if (args.Contains("--check-repeat"))
        {
            player.IsMuted = true;
            var log = Path.Combine(Program.Root, "repeat.txt");
            try
            {
                var items = songs.Where(s => s.Path.StartsWith(Path.Combine(Program.Root, "audio") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (items.Length != 2)
                    throw new InvalidOperationException("Expected two fixtures.");
                async Task WaitFor(Func<bool> ready, string description)
                {
                    for (int i = 0; i < 90 && !ready(); i++) await Task.Delay(100);
                    if (!ready()) throw new InvalidOperationException(description);
                }
                repeat = true;
                var mix = new Mix { Name = Guid.NewGuid().ToString(), Keys = items.Select(s => s.Id).ToList() };
                mixes.Add(mix);
                try
                {
                    void ClickPlaylistAction(string name)
                    {
                        UpdateLayout();
                        var button = Descendants<Button>(host).Single(b => b.ToolTip == null &&
                            System.Windows.Automation.AutomationProperties.GetName(b) == name);
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
                    }
                    mix.Keys.AddRange(["unavailable", items[0].Id]);
                    var saved = mix.Keys.ToArray();
                    Navigate("Playlists", mix.Name);
                    await WaitFor(() => overlay != null, "Missing playlist entry was not reported on open.");
                    Dismiss();
                    Navigate("Playlists", mix.Name);
                    await visit!.Pending!;
                    if (overlay != null) throw new InvalidOperationException("The playlist notice repeated after dismissal.");
                    ClickPlaylistAction("Shuffle");
                    await WaitFor(() => Playing && mix.Recent > 0, "Playlist shuffle did not start or update Recents.");
                    var shuffled = queue.Prepend(song).ToArray();
                    if (!shuffle || !repeat || playingMix != mix || past.Count != 0 || shuffled.Length != 3 ||
                        shuffled.Count(s => s == items[0]) != 2 || !shuffled.Contains(items[1]) ||
                        shuffled.SequenceEqual([items[0], items[1], items[0]]) || !mix.Keys.SequenceEqual(saved))
                        throw new InvalidOperationException("Shuffle lost entries, changed the saved order or included missing tracks.");
                    ClickPlaylistAction("Play all");
                    await WaitFor(() => !shuffle, "Playlist availability check did not complete.");
                    if (shuffle || playingMix != mix || song != items[0] || !queue.SequenceEqual([items[1], items[0]]))
                        throw new InvalidOperationException("Play all did not restore playlist order.");

                    long secondPlays = items[1].Local;
                    Play([new Song { Missing = true }, items[0], items[1]], 2, mix);
                    await WaitFor(() => items[1].Local > secondPlays, "Playlist did not complete its last song.");
                    if (song != items[0] || !queue.SequenceEqual([items[1]]) || past.Count != 0 || playingMix != mix)
                        throw new InvalidOperationException("Playlist did not wrap to its first playable song.");
                    for (int j = 0; j < 25 && mix.Recent == 0; j++) await Task.Delay(100);
                    if (!Mix.Read(db).Any(m => m.Name == mix.Name && m.Recent > 0 && !m.Edited))
                        throw new InvalidOperationException("Playlist playback was not saved in Recents.");
                }
                finally
                {
                    mixes.Remove(mix);
                    db.Put("mixes", mixes);
                }
                PlayCollection([items[0], new Song { Missing = true }, items[1]], true);
                await Task.Delay(400);
                if (!Playing || !shuffle || !repeat || song != items[1] || !queue.SequenceEqual([items[0]]) || past.Count != 0)
                    throw new InvalidOperationException("Shuffle did not start the full available album.");
                PlayQueued(0);
                Next();
                if (song != items[1] || !queue.SequenceEqual([items[0]]))
                    throw new InvalidOperationException("Jumping within the queue lost the shuffled album.");
                Previous();
                if (song != items[0] || NextInList != items[1])
                    throw new InvalidOperationException("Previous did not wrap to the last song.");
                PlayCollection(items, false);
                if (shuffle || song != items[0] || !queue.SequenceEqual([items[1]]))
                    throw new InvalidOperationException("Play album did not restore track order.");
                Play([items[0], items[0], items[1]]);
                Navigate("Queue");
                await Task.Delay(400);
                var current = active;
                var queued = chain!.Items[1];
                var view = Descendants<SongList>(host).Single();
                if (!view.Arm(new Point(18, 44), out _)) throw new InvalidOperationException("Queue grip missing");
                view.DropAt(new Point(18, 132));
                bool reordered = song == items[0] && active == current && queue[0] == items[1] &&
                    chain.Items[1] != queued && chain.Items.Count == 2;
                queue.Clear();
                ChangeQueue();
                bool kept = song == items[0] && active != null;
                if (!kept || !reordered || NextInList != song) throw new InvalidOperationException("Queue edit during repeat failed.");

                long first = items[0].Local, second = items[1].Local;
                PlayCollection(items, false);
                await WaitFor(() => items[0].Local > first, "First album song did not complete.");
                if (song != items[1] || NextInList != items[0]) throw new InvalidOperationException("Repeat skipped the second song.");
                await WaitFor(() => items[1].Local > second, "Second album song did not complete.");
                if (song != items[0] || chain?.Items.Count != 2 || !queue.SequenceEqual([items[1]]))
                    throw new InvalidOperationException("Album did not loop in order.");
                await WaitFor(() => items[0].Local == first + 2, "Second pass failed.");
                repeat = false;
                ChangeQueue();
                await WaitFor(() => active == null, "Repeat off did not stop after the last track.");
                if (items[1].Local != second + 2 || song != items[1]) throw new InvalidOperationException("Incorrect last completion.");
                File.WriteAllText(log, "PASS playlist Shuffle, Play all, duplicate and missing entries, playlist wrap, shuffled queue jump, Previous, reorder, clear, two album passes and stop with repeat off.");
            }
            catch (Exception ex) { File.WriteAllText(log, ex.ToString()); Environment.ExitCode = 1; }
            Close();
            return;
        }
        if (args.Contains("--check-player"))
        {
            player.IsMuted = true;
            var path = Path.Combine(Program.Root, "result.txt");
            try
            {
                var items = songs.Where(s => s.Path.StartsWith(Path.Combine(Program.Root, "audio") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Path).ToArray();
                if (items.Length != 2)
                    throw new InvalidOperationException("Expected two silent fixtures.");
                var initial = items.ToDictionary(s => s.Id, s => s.Local);
                var before = songs.Sum(s => s.Local);
                var perf = Environment.GetEnvironmentVariable("OPACITY_TEST_ARCHIVE");
                Task<string>? refresh = null;
                if (perf != null)
                    refresh = Task.Run(() => db.Import(perf, false, "", _ => { }));
                Play(items);
                Navigate("Now");
                for (int j = 0; j < 65; j++)
                {
                    if (j == 2)
                    {
                        player.Pause();
                        await Task.Delay(400);
                        if (Playing) throw new InvalidOperationException("Playback did not pause.");
                        File.AppendAllText(path, "Paused: True\n");
                        player.Play();
                    }
                    if (j == 5)
                        Navigate("Queue");
                    if (perf != null && j % 4 == 0)
                    {
                        trackSort = "Most played";
                        Navigate("Tracks");
                        Find(songs, "Eve");
                    }
                    await Task.Delay(200);
                    File.AppendAllText(path, $"{song?.Title} {player.PlaybackSession.PlaybackState} {Position:F2} {songs.Sum(s => s.Local)}\n");
                    if (active == null)
                        break;
                }
                if (refresh != null)
                    File.AppendAllText(path, await refresh + "\n");
                var completed = db.Load().ToDictionary(s => s.Id);
                if (active != null || completed.Values.Sum(s => s.Local) != before + 2 ||
                    items.Any(s => completed[s.Id].Local != s.Local || s.Local != initial[s.Id] + 1))
                    throw new InvalidOperationException("Expected exactly one completion per track and playback to stop.");
                File.AppendAllText(path, "PASS pause, transition and two completions\n");
            }
            catch (Exception x) { File.AppendAllText(path, x.ToString()); Environment.ExitCode = 1; }
            Close();
        }
        VisualCheck();
    }
}
