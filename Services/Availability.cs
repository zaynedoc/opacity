using System.Threading;
namespace Opal;

internal static class Availability
{
    // A slow or disconnected volume must never occupy the dispatcher or spawn a worker per row.
    static readonly SemaphoreSlim workers = new(2);
    internal static async Task<HashSet<string>> Missing(Song[] tracks, CancellationToken token)
    {
        await workers.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var seen = new HashSet<string>(TrackPath.Comparer);
                var missing = new HashSet<string>(TrackPath.Comparer);
                var offline = new HashSet<string>(TrackPath.Comparer);
                var checkedRoots = new HashSet<string>(TrackPath.Comparer);
                foreach (var track in tracks)
                {
                    token.ThrowIfCancellationRequested();
                    var path = track.Path;
                    if (!seen.Add(path)) continue;
                    var root = Path.GetPathRoot(path) ?? "";
                    if (offline.Contains(root) || !File.Exists(path))
                    {
                        missing.Add(path);
                        if (root != "" && checkedRoots.Add(root) && !Directory.Exists(root))
                            offline.Add(root);
                    }
                }
                return missing;
            }, token).ConfigureAwait(false);
        }
        finally { workers.Release(); }
    }
}
