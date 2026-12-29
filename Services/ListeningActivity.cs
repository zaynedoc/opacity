namespace Opal;

internal sealed record ActivityBin(ListeningRange Range, string Label, double Value);
internal sealed record ListeningActivity(string Unit, bool Hourly, ActivityBin[] Bins)
{
    // A snapshot belongs to its report bucket. Its individual listens have no exact time.
    public static ListeningActivity Build(ListenEntry[] entries, ListeningRange period, bool byTime)
    {
        var dated = entries.Where(e => e.At.HasValue && period.Contains(e.At)).ToArray();
        if (dated.Length == 0) return new("", false, []);
        var first = period == ListeningRange.Lifetime ? dated.Min(x => x.At!.Value).Date : period.From;
        var end = period == ListeningRange.Lifetime ? dated.Max(x => x.At!.Value).Date.AddDays(1) : period.Until;
        int days = (end - first).Days;
        bool hourly = days == 1, monthly = days > 210 || period.Mode == "Year";
        int step = days <= 31 ? 1 : 7;
        if (monthly) first = new DateTime(first.Year, first.Month, 1);
        int months = (end.Year - first.Year) * 12 + end.Month - first.Month + (end.Day > 1 ? 1 : 0);
        int stride = Math.Max(1, (months + 29) / 30);
        int count = hourly ? 24 : monthly ? (months + stride - 1) / stride : (days + step - 1) / step;
        var values = new double[count];
        foreach (var e in dated)
        {
            var at = e.At!.Value;
            int index = hourly ? at.Hour : monthly ? ((at.Year - first.Year) * 12 + at.Month - first.Month) / stride
                : (at.Date - first).Days / step;
            values[index] += byTime ? e.Seconds : e.Count;
        }
        string Label(int i)
        {
            var d = hourly ? first.AddHours(i) : monthly ? first.AddMonths(i * stride) : first.AddDays(i * step);
            return d.ToString(hourly ? "h tt" : monthly ? months > 12 ? "MMM yy" : "MMM" : days == 7 ? "ddd" : "MMM d");
        }
        var bins = new ActivityBin[count];
        for (int i = 0; i < count; i++)
        {
            var start = hourly ? first.AddHours(i) : monthly ? first.AddMonths(i * stride) : first.AddDays(i * step);
            var until = hourly ? start.AddHours(1) : monthly ? start.AddMonths(stride) : start.AddDays(step);
            if (until > end) until = end;
            if (start < period.From) start = period.From;
            var range = new ListeningRange(until == start.AddDays(1) ? "Day" : "Custom", start, until);
            bins[i] = new(range, Label(i), values[i]);
        }
        string unit = hourly ? (dated.Any(e => e.Since != null) ? "Report hour" : "Hourly") : monthly ? stride > 1 ? $"Every {stride} months" : "Monthly" : step == 1 ? "Daily" : "Weekly";
        return new(unit, hourly, bins);
    }
}
