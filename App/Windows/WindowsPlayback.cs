using Windows.Media.Core;
using Windows.Media.Playback;

namespace Opal;

internal sealed class WindowsPlayback : IDisposable
{
    readonly Windows.Media.Playback.MediaPlayer engine = new();
    MediaPlaybackList? chain;
    readonly Action<Action> dispatch;
    readonly Action ended;
    readonly Action<string> failed;

    public MediaPlaybackItem? Active { get; private set; }
    public IList<MediaPlaybackItem>? Prepared => chain?.Items;
    public MediaPlaybackState State => engine.PlaybackSession.PlaybackState;
    public bool Playing => State == MediaPlaybackState.Playing;
    public double Duration => engine.PlaybackSession.NaturalDuration.TotalSeconds;
    public double Position
    {
        get => engine.PlaybackSession.Position.TotalSeconds;
        set => engine.PlaybackSession.Position = TimeSpan.FromSeconds(value);
    }
    public double Volume { get => engine.Volume; set => engine.Volume = value; }
    public bool IsMuted { get => engine.IsMuted; set => engine.IsMuted = value; }
    public void Play() => engine.Play();
    public void Pause() => engine.Pause();

    public WindowsPlayback(Action<Action> post, Action onEnd, Action<string> onError, Func<bool> last)
    {
        dispatch = post;
        ended = onEnd;
        failed = onError;
        engine.MediaFailed += (_, e) => dispatch(() => { if (Active != null) failed(e.ErrorMessage); });
        engine.MediaEnded += (_, _) =>
        {
            var item = Active;
            dispatch(() => { if (Active != null && Active == item && last()) ended(); });
        };
    }

    static MediaPlaybackItem Item(Song song) => new(MediaSource.CreateFromUri(new Uri(song.Path)));

    public void Open(Song song, Song? next)
    {
        var list = new MediaPlaybackList();
        Active = Item(song);
        list.Items.Add(Active);
        chain = list;
        PrepareNext(next);
        list.CurrentItemChanged += (_, args) =>
        {
            var reason = args.Reason;
            var old = args.OldItem;
            dispatch(() =>
            {
                if (list != chain || old == null || old != Active) return;
                if (reason == MediaPlaybackItemChangedReason.EndOfStream) ended();
                else if (reason == MediaPlaybackItemChangedReason.Error) failed("Unable to decode audio.");
            });
        };
        engine.Source = list;
        Play();
    }

    public bool FollowNext()
    {
        Active = chain?.CurrentItem;
        return Active != null;
    }

    public void PrepareNext(Song? next)
    {
        if (chain == null || Active == null) return;
        var list = chain.Items;
        int i = list.IndexOf(Active);
        if (i < 0) return;
        // The shared queue owns history. Only preload one track in the decoder.
        while (i-- > 0) list.RemoveAt(0);
        while (list.Count > 1) list.RemoveAt(list.Count - 1);
        if (next != null) list.Add(Item(next));
    }

    public void Clear()
    {
        Active = null;
        chain = null;
        engine.Source = null;
    }

    public void Dispose()
    {
        Pause();
        Clear();
        engine.Dispose();
    }
}
