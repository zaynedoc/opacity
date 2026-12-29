#if !WINDOWS
using LibVLCSharp.Shared;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Opacity.Trial;

internal sealed class VlcAudio : IAudio
{
    readonly LibVLC vlc;
    readonly MediaPlayer player;
    volatile bool ended;
    volatile string? error;

    public VlcAudio(string path, int volume)
    {
        Core.Initialize();
        vlc = new LibVLC("--no-video", "--no-media-library", "--no-metadata-network-access",
            "--no-audio-time-stretch", "--quiet");
        player = new MediaPlayer(vlc);
        using var file = new Media(vlc, path, FromType.FromPath);
        player.EndReached += (_, _) => ended = true;
        player.EncounteredError += (_, _) => error = "LibVLC could not play the test file";
        Volume(volume);
        if (!player.Play(file)) error = "LibVLC failed to start";
    }

    public double Position => Math.Max(0, player.Time) / 1000d;
    public double Duration => Math.Max(0, player.Length) / 1000d;
    public bool Ended => ended;
    public string? Error => error;
    public void Pause(bool value) => player.SetPause(value);
    public void Seek(double seconds) => player.Time = (long)(seconds * 1000);
    public void Volume(int value) => player.Volume = value;
    public void Dispose()
    {
        player.Stop();
        player.Dispose();
        vlc.Dispose();
    }
}

internal sealed class MpvAudio : IAudio
{
    const string Lib = "libmpv.so.2";
    [DllImport(Lib)] static extern IntPtr mpv_create();
    [DllImport(Lib)] static extern int mpv_initialize(IntPtr ctx);
    [DllImport(Lib)] static extern int mpv_set_option_string(IntPtr ctx, string name, string value);
    [DllImport(Lib)] static extern int mpv_set_property_string(IntPtr ctx, string name, string value);
    [DllImport(Lib)] static extern int mpv_get_property(IntPtr ctx, string name, int format, out double result);
    [DllImport(Lib)] static extern int mpv_command(IntPtr ctx, IntPtr[] arguments);
    [DllImport(Lib)] static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);
    [DllImport(Lib)] static extern void mpv_terminate_destroy(IntPtr ctx);

    [StructLayout(LayoutKind.Sequential)]
    struct Event { public int Id, Error; public ulong UserData; public IntPtr Data; }

    readonly IntPtr handle;
    bool ended;
    string? error;

    public MpvAudio(string path, int volume)
    {
        handle = mpv_create();
        if (handle == IntPtr.Zero) throw new InvalidOperationException("mpv_create failed");
        try
        {
            foreach (var key in new[] { "video", "config", "ytdl", "load-scripts", "audio-display", "terminal" })
                Check(mpv_set_option_string(handle, key, "no"), key);
            Check(mpv_set_option_string(handle, "idle", "yes"), "idle");
            Check(mpv_initialize(handle), "initialize");
            Volume(volume);
            Command("loadfile", path);
        }
        catch { Dispose(); throw; }
    }

    static void Check(int status, string action)
    {
        if (status < 0) throw new InvalidOperationException($"mpv {action} failed ({status})");
    }

    void Command(params string[] args)
    {
        var pointers = new IntPtr[args.Length + 1];
        try
        {
            for (int i = 0; i < args.Length; i++) pointers[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
            Check(mpv_command(handle, pointers), args[0]);
        }
        finally { foreach (var p in pointers) Marshal.FreeCoTaskMem(p); }
    }

    void Poll()
    {
        while (true)
        {
            var e = Marshal.PtrToStructure<Event>(mpv_wait_event(handle, 0));
            if (e.Id == 0) return;
            if (e.Id == 7) // MPV_EVENT_END_FILE. First field is mpv_end_file_reason.
            {
                int reason = Marshal.ReadInt32(e.Data);
                if (reason == 0) ended = true;
                else error = $"mpv stopped with reason {reason}";
            }
        }
    }

    double Read(string name) => mpv_get_property(handle, name, 5, out double value) >= 0 ? value : 0;
    public double Position => Read("time-pos");
    public double Duration => Read("duration");
    public bool Ended { get { Poll(); return ended; } }
    public string? Error { get { Poll(); return error; } }
    public void Pause(bool value) => Check(mpv_set_property_string(handle, "pause", value ? "yes" : "no"), "pause");
    public void Seek(double seconds) => Command("seek", seconds.ToString(CultureInfo.InvariantCulture), "absolute+exact");
    public void Volume(int value) => Check(mpv_set_property_string(handle, "volume", value.ToString(CultureInfo.InvariantCulture)), "volume");
    public void Dispose() => mpv_terminate_destroy(handle);
}
#endif
