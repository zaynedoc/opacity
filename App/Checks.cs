namespace Opal;

internal partial class Shell
{
    partial void VisualCheck();
    async partial void Verify()
    {
        if (Environment.GetEnvironmentVariable("OPACITY_PROFILE") == null)
            return;
        if (args.Contains("--check-repeat"))
        {
            player.IsMuted = true;
            var log = Path.Combine(Program.Root, "repeat.txt");
            try
            {
                var items = songs.Where(s => s.Path.StartsWith(Path.Combine(Program.Root, "audio") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (items.Length != 2)
                    throw new InvalidOperationException("Expected two fixtures.");
                var start = songs.Sum(s => s.Local);
                Play(items);
                await Task.Delay(400);
                queue.Clear();
                ChangeQueue();
                bool kept = song == items[0] && active != null;
                repeat = true;
                ChangeQueue();
                for (int j = 0; j < 100 && songs.Sum(s => s.Local) < 2 + start; j++)
                    await Task.Delay(120);
                repeat = false;
                Next();
                File.WriteAllText(log, $"Clear kept current: {kept}, repeat completions: {db.Load().Sum(s => s.Local) - start}");
            }
            catch (Exception ex) { File.WriteAllText(log, ex.ToString()); }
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
                        File.AppendAllText(path, "Paused: " + (!Playing) + "\n");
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
                File.AppendAllText(path, "New completions: " + (db.Load().Sum(s => s.Local) - before) + "\n");
            }
            catch (Exception x) { File.AppendAllText(path, x.ToString()); }
            Close();
        }
        VisualCheck();
    }
}
