namespace Opal;

internal sealed class Listen
{
    readonly List<(double start, double end)> parts = new();
    double from, position;
    bool ended;
    public string Token = Guid.NewGuid().ToString();
    public void Seek(double seconds)
    {
        if (position > from)
            parts.Add((from, position));
        position = from = seconds;
    }
    public void Sample(double p)
    {
        if (p < position - .3 || p > position + 2)
            Seek(p);
        else
            position = Math.Max(position, p);
    }
    public bool Finish(double duration, bool natural)
    {
        if (ended || !natural || duration <= 0)
            return false;
        ended = true;
        if (duration - position < 1.1 && position > from)
            position = duration;
        Seek(duration);
        double played = 0, edge = 0;
        foreach (var (start, end) in parts.OrderBy(x => x.start))
        {
            played += Math.Max(0, Math.Min(duration, end) - Math.Max(start, edge));
            edge = Math.Max(edge, end);
        }
        return played >= duration * .5;
    }
}
