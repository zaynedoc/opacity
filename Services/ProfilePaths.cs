namespace Opal;

internal sealed record ProfilePaths(string Data, string Cache, string State)
{
    public static ProfilePaths Current() => Resolve(OperatingSystem.IsWindows(),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetEnvironmentVariable);

    internal static ProfilePaths Resolve(bool windows, string home, string local, Func<string, string?> env)
    {
        if (env("OPACITY_PROFILE") is { Length: > 0 } path)
        {
            var root = Path.GetFullPath(path);
            return new(root, Path.Combine(root, "Cache"), Path.Combine(root, "State"));
        }
        if (windows)
        {
            var root = Path.Combine(local, "Opacity");
            return new(root, root, root);
        }
        string Base(string key, string fallback) =>
            Path.Combine(env(key) is string value && Path.IsPathFullyQualified(value)
                ? value : Path.Combine(home, fallback.Replace('/', Path.DirectorySeparatorChar)), "opacity");
        return new(Base("XDG_DATA_HOME", ".local/share"), Base("XDG_CACHE_HOME", ".cache"),
            Base("XDG_STATE_HOME", ".local/state"));
    }
}

internal static class TrackPath
{
    public static StringComparer Comparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static string Key(string path) => path.StartsWith('/')
        ? SourceRow.Hash("linux\0" + path)
        : SourceRow.Hash(path.Trim().ToUpperInvariant());

    public static string Name(string path) => path.StartsWith('/')
        ? Path.GetFileName(path) : path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
}
