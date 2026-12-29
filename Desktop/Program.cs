using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Opal;

namespace Opacity.Desktop;

internal static class Program
{
    public static string? Sample { get; private set; }
    public static int Minutes { get; private set; }
    public static string? Capture { get; private set; }
    public static string Root { get; private set; } = "";
    public static int Result;

    [STAThread]
    public static int Main(string[] args)
    {
        string? Option(string key) => args.FirstOrDefault(s => s.StartsWith(key + "="))?[(key.Length + 1)..];
        string? log = Option("--log");
        try
        {
            if (log != null)
            {
                var writer = new StreamWriter(new FileStream(log, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
                Console.SetOut(writer);
                Console.SetError(writer);
            }
            if (Option("--verify") is string sandbox)
            {
                Task.Run(() => Diagnostics.Verify(sandbox)).GetAwaiter().GetResult();
                return 0;
            }
            if (Option("--reopen") is string path) { Diagnostics.Reopen(path); return 0; }
            Capture = Option("--capture");
            Sample = Option("--sample");
            if (int.TryParse(Option("--minutes"), out var minutes)) Minutes = Math.Clamp(minutes, 0, 120);
            if ((Capture ?? Sample) is string output)
            {
                Diagnostics.RequireNew(output);
                Root = Path.Combine(output, "fixture");
                if (Sample != null) Diagnostics.Seed(Root, true);
            }
            else
            {
                var data = ProfilePaths.Current().Data;
                Root = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OPACITY_PROFILE"))
                    ? Path.Combine(data, "ListeningPreview") : data + "-preview";
            }
            Directory.CreateDirectory(Root);
            using var guard = new FileStream(Path.Combine(Root, "preview.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            var app = AppBuilder.Configure<DesktopApp>().UsePlatformDetect();
            if (OperatingSystem.IsLinux() && args.Contains("--software"))
                app.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
            int result = app.StartWithClassicDesktopLifetime(args);
            return result == 0 ? Result : result;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            if (log == null && Root != "")
            {
                try { File.AppendAllText(Path.Combine(Root, "startup.log"), ex + Environment.NewLine); }
                catch (Exception) { /* stderr remains available on Linux */ }
            }
            return 1;
        }
    }
}

internal sealed class DesktopApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
