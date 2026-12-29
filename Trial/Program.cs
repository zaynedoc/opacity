using System.Diagnostics;
using Avalonia;
using SQLitePCL;

namespace Opacity.Trial;

internal static class Program
{
    public static string Backend { get; private set; } = Engine.Default;
    public static string? Capture { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            string? Option(string key) => args.FirstOrDefault(x => x.StartsWith(key + "="))?[(key.Length + 1)..];
            Backend = Option("--engine") ?? Engine.Default;
            Capture = Option("--capture");
            if (Backend != Engine.Default && !(OperatingSystem.IsLinux() && Backend == "mpv"))
                throw new ArgumentException("Unsupported audio engine on this platform");
            if (args.Contains("--verify")) { Task.Run(Verify).GetAwaiter().GetResult(); return 0; }
            if (Capture != null)
            {
                if (!Path.IsPathFullyQualified(Capture) || Directory.Exists(Capture))
                    throw new ArgumentException("Choose a new absolute capture directory");
                Directory.CreateDirectory(Capture);
            }
            var app = AppBuilder.Configure<TrialApp>().UsePlatformDetect();
            if (OperatingSystem.IsLinux() && args.Contains("--software"))
                app.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
            return app.StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static void Verify()
    {
        var watch = Stopwatch.StartNew();
        void Log(string line) => Console.WriteLine($"{watch.ElapsedMilliseconds,6} ms  {line}");
        using var session = new Session(Backend, true);
        session.Seed();
        Log($"{Backend} / {Environment.OSVersion} / .NET {Environment.Version} / SQLite {SQLitePCL.raw.sqlite3_libversion().utf8_to_string()}");
        Log($"Optical devices found: {session.Devices.Length}");
        if (session.Tracks.Count != 5000 || session.VerifyDatabase() != "") throw new Exception("Fixture mismatch");
        Log("PASS SQLite reopen, integrity and 5000 tracks");
        void Until(Func<bool> ready, int timeout = 11000)
        {
            long limit = watch.ElapsedMilliseconds + timeout;
            while (!ready())
            {
                if (watch.ElapsedMilliseconds >= limit)
                    throw new TimeoutException($"{session.Current.Format}, index {session.Index}, position {session.Position:F2}, duration {session.Duration:F2}, completed {session.Completed}");
                Thread.Sleep(50);
                session.Tick();
            }
        }

        var boundary = new Opal.Listen();
        boundary.Sample(2);
        if (!boundary.Finish(4, natural: true)) throw new Exception("Exactly half should count");
        var duplicate = new Opal.Listen();
        duplicate.Sample(1);
        duplicate.Seek(0);
        duplicate.Sample(1);
        if (duplicate.Finish(4, natural: true)) throw new Exception("Repeated intervals were counted twice");
        Log("PASS exact half and overlapping intervals");
        session.Start(0);
        Until(() => session.Position > .45);
        session.Toggle();
        Thread.Sleep(250);
        var pausedAt = session.DecoderPosition;
        Thread.Sleep(450);
        if (Math.Abs(session.DecoderPosition - pausedAt) > .15) throw new Exception("Decoder advanced during pause");
        session.Toggle();
        session.Tick();
        Until(() => session.Position > pausedAt + .1);
        session.Seek(.81);
        Until(() => session.DecoderPosition > 3 && session.DecoderPosition < 4 && session.Index == 0);
        Until(() => session.Index == 1);
        session.Stop();
        if (session.Completed != 0 || session.VerifyDatabase() != "") throw new Exception("Skipped audio was counted");
        Log("PASS pause, resume, seek, under-half rejection, manual stop");

        session.Start(0);
        for (int i = 0; i < session.FixtureCount; i++)
        {
            var format = session.Current.Format;
            Until(() => session.Position > .1 && session.Index == i);
            Log($"{format} advancing, duration {session.Duration:F3}s, previous end to progress {session.TransitionMs?.ToString() ?? "n/a"} ms");
            if (Math.Abs(session.Duration - 4) > .25) throw new Exception("Incorrect duration");
            Until(() => session.Index != i || !session.Started);
            if (session.Completed != i+1) throw new Exception($"{format} listen mismatch");
            Log($"PASS {format} natural end");
        }
        session.Tick();
        if (session.VerifyDatabase() != "0,1,2" || session.Started) throw new Exception("Unexpected event sequence");
        Log("PASS three unique completions, reopen and stop");
    }
}
