namespace Opacity.Audio;

// Each decoder instance represents one attempt. Retired instances cannot
// deliver a late EOF to a new track, even when the same file repeats.
internal interface IAudio : IDisposable
{
    double Position { get; }
    double Duration { get; }
    bool Ended { get; }
    string? Error { get; }
    void Pause(bool value);
    void Seek(double seconds);
    void Volume(int value);
}

internal static class Engine
{
#if WINDOWS
    public const string Default = "windows";
#else
    public const string Default = "vlc";
#endif

    public static IAudio Open(string name, string file, int volume) => name switch
    {
#if WINDOWS
        "windows" => new WindowsAudio(file, volume),
#else
        "vlc" => new VlcAudio(file, volume),
        "mpv" => new MpvAudio(file, volume),
#endif
        _ => throw new ArgumentException($"Unsupported engine {name}")
    };

    public static string[] OpticalDevices()
    {
        if (OperatingSystem.IsWindows())
            return DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.CDRom).Select(x => x.Name).ToArray();

        const string root = "/sys/class/block";
        if (!Directory.Exists(root)) return [];
        List<string> found = [];
        foreach (var entry in Directory.EnumerateDirectories(root, "sr*"))
        {
            try
            {
                if (File.ReadAllText(Path.Combine(entry, "device/type")).Trim() == "5")
                    found.Add("/dev/" + Path.GetFileName(entry));
            }
            catch (IOException) { } // Hot unplug.
            catch (UnauthorizedAccessException) { }
        }
        return found.ToArray();
    }
}

#if WINDOWS
internal sealed class WindowsAudio : IAudio
{
    readonly Windows.Media.Playback.MediaPlayer player = new();
    readonly Windows.Media.Core.MediaSource source;
    volatile bool ended;
    volatile string? error;

    public WindowsAudio(string path, int volume)
    {
        source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(path));
        player.MediaEnded += (_, _) => ended = true;
        player.MediaFailed += (_, e) => error = e.ErrorMessage;
        Volume(volume);
        player.Source = source;
        player.Play();
    }

    public double Position => player.PlaybackSession.Position.TotalSeconds;
    public double Duration => player.PlaybackSession.NaturalDuration.TotalSeconds;
    public bool Ended => ended;
    public string? Error => error;
    public void Pause(bool value) { if (value) player.Pause(); else player.Play(); }
    public void Seek(double seconds) => player.PlaybackSession.Position = TimeSpan.FromSeconds(seconds);
    public void Volume(int value) => player.Volume = value / 100d;
    public void Dispose()
    {
        player.Pause();
        player.Source = null;
        player.Dispose();
        source.Dispose();
    }
}
#endif
