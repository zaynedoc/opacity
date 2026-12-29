using System.Diagnostics;
using System.Globalization;

namespace Opacity.Desktop;

internal sealed partial class MainWindow
{
    // Sample only our process and synthetic media. Each run has a fresh profile.
    // Energy readings are raw system-wide battery totals, never attributed to the player.
    async Task SamplePlayback(string output)
    {
        try
        {
            var song = songs.Single(s => s.Title.StartsWith("Dramaturgy"));
            var tracks = new[] { song };
            if (Program.Minutes > 0)
            {
                var folder = Directory.CreateDirectory(Path.Combine(output, "formats")).FullName;
                foreach (var suffix in new[] { "mp3", "flac" })
                {
                    var psi = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
                    foreach (string option in new[] { "-v", "error", "-nostdin", "-i", song.Path, Path.Combine(folder, "sample." + suffix) })
                        psi.ArgumentList.Add(option);
                    using var ffmpeg = Process.Start(psi)!;
                    await ffmpeg.WaitForExitAsync();
                    if (ffmpeg.ExitCode != 0) throw new IOException("Could not encode silent sample.");
                }
                await Reload(folder);
                tracks = songs.Where(s => Path.GetDirectoryName(s.Path) == folder).OrderBy(s => s.Path).ToArray();
                Diagnostics.Check(tracks.Length == 2, "two encoded formats");
            }
            Go("Home");
            using var p = Process.GetCurrentProcess();
            using var csv = File.CreateText(Path.Combine(output, "samples.csv"));
            csv.AutoFlush = true;
            csv.WriteLine("stage,elapsed_seconds,working_set_bytes,private_bytes,pss_kib,swap_kib,managed_bytes,cpu_seconds,energy_uwh,completed");
            var watch = Stopwatch.StartNew();
            var power = new DirectoryInfo("/sys/class/power_supply");
            var batteries = OperatingSystem.IsLinux() && power.Exists
                ? power.GetDirectories("BAT*").Select(b => Path.Combine(b.FullName, "energy_now")).Where(File.Exists).ToArray()
                : [];
            async Task Sample(string stage, int seconds)
            {
                var end = watch.Elapsed.TotalSeconds + seconds;
                while (watch.Elapsed.TotalSeconds < end)
                {
                    await Task.Delay(1000);
                    if (failure != null) throw new IOException(failure);
                    p.Refresh();
                    var memory = OperatingSystem.IsLinux() && File.Exists("/proc/self/smaps_rollup")
                        ? File.ReadAllLines("/proc/self/smaps_rollup") : [];
                    string? Field(string key) => memory.FirstOrDefault(line => line.StartsWith(key + ":"))?
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries)[1];
                    long? energy = null;
                    try
                    {
                        if (batteries.Length > 0) energy = batteries.Sum(path => long.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    csv.WriteLine(FormattableString.Invariant($"{stage},{watch.Elapsed.TotalSeconds:F2},{p.WorkingSet64},{p.PrivateMemorySize64},{Field("Pss")},{Field("Swap")},{GC.GetTotalMemory(false)},{p.TotalProcessorTime.TotalSeconds:F3},{energy},{player.Completions}"));
                }
            }
            int minutes = Program.Minutes;
            await Sample("idle", minutes == 0 ? 6 : minutes * 60);
            player.SetVolume(0);
            player.Repeat = true;
            Run(() => player.Play(tracks));
            await Sample("playing", minutes == 0 ? 16 : minutes * 60);
            Diagnostics.Check(player.Playing && (player.Position > 1 || player.Completions > 0), "playback advanced");
            Run(player.Toggle);
            await Sample("paused", minutes == 0 ? 5 : 30);
            Diagnostics.Check(!player.Playing && player.Active, "paused sample");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Program.Result = 1;
        }
        finally { Close(); }
    }
}
